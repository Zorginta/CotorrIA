using System.Text.Json;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public sealed record AiMemoryExchange(string Question, string Response);

public sealed class AiMemory
{
    public const int MaxExchangesPerUser = 10;
    public const int MaxUsers = 1000;
    private const int SaveIntervalMs = 5000;
    private const string DiskErrorEvent = "DISCO_FALLO";
    private const string AiErrorEvent = "IA_FALLO";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed class StoredUser
    {
        public long LastUsed { get; set; }
        public List<AiMemoryExchange> Exchanges { get; set; } = new();
    }

    private sealed class StoredState
    {
        public Dictionary<string, StoredUser> Users { get; set; } = new();
    }

    private readonly object sync = new();
    private readonly object saveLock = new();
    private readonly object scheduleLock = new();
    private readonly string filePath;
    private readonly Action<string, string> writeFile;
    private readonly AppLogger? logger;
    private readonly Dictionary<string, StoredUser> users =
        new(StringComparer.OrdinalIgnoreCase);
    private long generation;
    private long useSequence;
    private bool dirty;
    private bool saveRunning;
    private long lastSaveStartedMs = long.MinValue;

    public AiMemory(AppLogger? logger = null)
        : this(Path.Combine(AppConfig.ConfigDirectory, "ai-memory.json"), logger: logger)
    {
    }

    public AiMemory(string filePath, Action<string, string>? writeFile = null, AppLogger? logger = null)
    {
        this.filePath = filePath ?? "";
        this.writeFile = writeFile ?? WriteFileAtomic;
        this.logger = logger;
        lock (sync)
        {
            LoadLocked();
        }
    }

    public long Generation
    {
        get
        {
            lock (sync)
            {
                return generation;
            }
        }
    }

    public bool TryAddExchange(
        string user,
        string question,
        string response,
        long expectedGeneration)
    {
        var normalized = NormalizeUser(user);
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(response))
            return false;

        lock (sync)
        {
            try
            {
                if (generation != expectedGeneration)
                    return false;

                if (!users.TryGetValue(normalized, out var stored))
                {
                    stored = new StoredUser();
                    users[normalized] = stored;
                }

                stored.LastUsed = ++useSequence;
                stored.Exchanges.Add(new AiMemoryExchange(question ?? "", response));
                if (stored.Exchanges.Count > MaxExchangesPerUser)
                {
                    stored.Exchanges.RemoveRange(
                        0, stored.Exchanges.Count - MaxExchangesPerUser);
                }

                TrimUsersLocked();
                dirty = true;
            }
            catch (Exception ex)
            {
                logger?.LogException(AiErrorEvent, ex, normalized);
                return false;
            }
        }

        ScheduleSaveIfDue();
        return true;
    }

    public IReadOnlyList<AiMemoryExchange> GetByUser(
        string user,
        int maxCount = MaxExchangesPerUser)
    {
        var normalized = NormalizeUser(user);
        if (normalized.Length == 0 || maxCount <= 0)
            return Array.Empty<AiMemoryExchange>();

        lock (sync)
        {
            if (!users.TryGetValue(normalized, out var stored))
                return Array.Empty<AiMemoryExchange>();

            var result = new List<AiMemoryExchange>();
            for (var index = stored.Exchanges.Count - 1;
                 index >= 0 && result.Count < maxCount;
                 index--)
            {
                result.Add(stored.Exchanges[index]);
            }

            return result;
        }
    }

    public void Clear()
    {
        lock (sync)
        {
            users.Clear();
            generation++;
            dirty = true;
        }

        ScheduleSaveIfDue();
    }

    public int RemoveByUser(string user)
    {
        var normalized = NormalizeUser(user);
        if (normalized.Length == 0)
            return 0;

        int removed;
        lock (sync)
        {
            if (!users.TryGetValue(normalized, out var stored))
                return 0;

            removed = stored.Exchanges.Count;
            users.Remove(normalized);
            dirty = true;
        }

        ScheduleSaveIfDue();
        return removed;
    }

    public void Flush()
    {
        SaveState();
    }

    private static string NormalizeUser(string? user) =>
        (user ?? "").Trim().TrimStart('@').Trim().ToLowerInvariant();

    private void TrimUsersLocked()
    {
        while (users.Count > MaxUsers)
        {
            string? oldestKey = null;
            var oldestUsed = long.MaxValue;
            foreach (var pair in users)
            {
                if (pair.Value.LastUsed < oldestUsed)
                {
                    oldestUsed = pair.Value.LastUsed;
                    oldestKey = pair.Key;
                }
            }

            if (oldestKey is null)
                return;
            users.Remove(oldestKey);
        }
    }

    private void ScheduleSaveIfDue()
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        lock (scheduleLock)
        {
            if (saveRunning)
                return;

            lock (sync)
            {
                if (!dirty)
                    return;
            }

            var nowMs = Environment.TickCount64;
            if (lastSaveStartedMs != long.MinValue &&
                nowMs - lastSaveStartedMs < SaveIntervalMs)
                return;

            saveRunning = true;
            lastSaveStartedMs = nowMs;
        }

        try
        {
            _ = Task.Run(RunScheduledSave);
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
            lock (scheduleLock)
            {
                saveRunning = false;
            }
        }
    }

    private void RunScheduledSave()
    {
        try
        {
            SaveState();
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
        }
        finally
        {
            lock (scheduleLock)
            {
                saveRunning = false;
            }
        }
    }

    private void SaveState()
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        lock (saveLock)
        {
            string json;
            lock (sync)
            {
                if (!dirty)
                    return;

                dirty = false;
                try
                {
                    var state = new StoredState();
                    foreach (var pair in users)
                    {
                        if (pair.Value.Exchanges.Count == 0)
                            continue;
                        var copy = new StoredUser
                        {
                            LastUsed = pair.Value.LastUsed,
                            Exchanges = new List<AiMemoryExchange>(pair.Value.Exchanges)
                        };
                        state.Users[pair.Key] = copy;
                    }

                    json = JsonSerializer.Serialize(state, JsonOptions);
                }
                catch (Exception ex)
                {
                    logger?.LogException(DiskErrorEvent, ex);
                    dirty = true;
                    return;
                }
            }

            try
            {
                writeFile(filePath, json);
            }
            catch (Exception ex)
            {
                logger?.LogException(DiskErrorEvent, ex);
                lock (sync)
                {
                    dirty = true;
                }
            }
        }
    }

    private static void WriteFileAtomic(string path, string json)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    private void LoadLocked()
    {
        users.Clear();
        useSequence = 0;
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        try
        {
            if (!File.Exists(filePath))
                return;

            var json = File.ReadAllText(filePath);
            var state = JsonSerializer.Deserialize<StoredState>(json, JsonOptions);
            if (state?.Users is null)
                return;

            foreach (var pair in state.Users)
            {
                var key = NormalizeUser(pair.Key);
                if (key.Length == 0 || pair.Value is null)
                    continue;

                var stored = new StoredUser { LastUsed = pair.Value.LastUsed };
                if (pair.Value.Exchanges is not null)
                {
                    foreach (var exchange in pair.Value.Exchanges)
                    {
                        if (exchange is not null &&
                            !string.IsNullOrWhiteSpace(exchange.Response))
                        {
                            stored.Exchanges.Add(exchange);
                        }
                    }
                }

                if (stored.Exchanges.Count > MaxExchangesPerUser)
                {
                    stored.Exchanges.RemoveRange(
                        0, stored.Exchanges.Count - MaxExchangesPerUser);
                }

                if (stored.Exchanges.Count == 0)
                    continue;

                users[key] = stored;
                if (stored.LastUsed > useSequence)
                    useSequence = stored.LastUsed;
            }

            TrimUsersLocked();
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
            users.Clear();
            useSequence = 0;
        }
    }
}
