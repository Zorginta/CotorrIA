using System.Text.Json;
using System.Text.Json.Serialization;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public enum AiHistoryResult
{
    Respuesta,
    FraseDeError,
    Silencio
}

public sealed record AiHistoryEntry(
    DateTime Timestamp,
    string User,
    string Question,
    AiHistoryResult Result,
    string Response);

public sealed class AiHistory
{
    public const int MaxEntries = 200;
    private const string DiskErrorEvent = "DISCO_FALLO";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object sync = new();
    private readonly string filePath;
    private readonly AppLogger? logger;
    private readonly List<AiHistoryEntry> entries = new();

    public event EventHandler? Changed;

    public AiHistory(AppLogger? logger = null)
        : this(Path.Combine(AppConfig.ConfigDirectory, "ai-history.json"), logger: logger)
    {
    }

    public AiHistory(string filePath, AppLogger? logger = null)
    {
        this.filePath = filePath ?? "";
        this.logger = logger;
        lock (sync)
        {
            LoadLocked();
        }
    }

    public void Add(AiHistoryEntry entry)
    {
        if (entry is null)
            return;

        var notify = false;
        lock (sync)
        {
            try
            {
                entries.Add(entry);
                if (entries.Count > MaxEntries)
                    entries.RemoveRange(0, entries.Count - MaxEntries);
                SaveLocked();
                notify = true;
            }
            catch (Exception ex)
            {
                logger?.LogException(DiskErrorEvent, ex, entry.User);
            }
        }

        if (notify)
            RaiseChanged();
    }

    public IReadOnlyList<AiHistoryEntry> GetAll()
    {
        lock (sync)
        {
            var copy = new List<AiHistoryEntry>(entries);
            copy.Reverse();
            return copy;
        }
    }

    public IReadOnlyList<AiHistoryEntry> GetByUser(string user, int maxCount = MaxEntries)
    {
        lock (sync)
        {
            if (string.IsNullOrWhiteSpace(user) || maxCount <= 0)
                return Array.Empty<AiHistoryEntry>();

            var result = new List<AiHistoryEntry>();
            for (var index = entries.Count - 1;
                 index >= 0 && result.Count < maxCount;
                 index--)
            {
                if (string.Equals(entries[index].User, user, StringComparison.OrdinalIgnoreCase))
                    result.Add(entries[index]);
            }

            return result;
        }
    }

    public void Clear()
    {
        lock (sync)
        {
            entries.Clear();
            SaveLocked();
        }

        RaiseChanged();
    }

    public int RemoveByUser(string user)
    {
        int removed;
        lock (sync)
        {
            if (string.IsNullOrWhiteSpace(user))
                return 0;

            removed = entries.RemoveAll(entry =>
                entry is not null &&
                string.Equals(entry.User, user, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
                SaveLocked();
        }

        if (removed > 0)
            RaiseChanged();
        return removed;
    }

    private void RaiseChanged()
    {
        var handlers = Changed;
        if (handlers is null)
            return;

        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                logger?.LogException("HISTORIAL_EVENTO", ex);
            }
        }
    }

    private void LoadLocked()
    {
        entries.Clear();
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        try
        {
            if (!File.Exists(filePath))
                return;

            var json = File.ReadAllText(filePath);
            var loaded = JsonSerializer.Deserialize<List<AiHistoryEntry>>(json, JsonOptions);
            if (loaded is null)
                return;

            foreach (var entry in loaded)
            {
                if (entry is not null)
                    entries.Add(entry);
            }

            if (entries.Count > MaxEntries)
                entries.RemoveRange(0, entries.Count - MaxEntries);
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
            entries.Clear();
        }
    }

    private void SaveLocked()
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        try
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var json = JsonSerializer.Serialize(entries, JsonOptions);
            var tempPath = filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
        }
    }
}
