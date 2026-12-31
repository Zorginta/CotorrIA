using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public sealed class AiUserLimiter
{
    private const int SaveIntervalMs = 5000;
    private const string DiskErrorEvent = "DISCO_FALLO";
    private const string AiErrorEvent = "IA_FALLO";

    private readonly object sync = new();
    private readonly object saveLock = new();
    private readonly object scheduleLock = new();
    private readonly string stateFilePath;
    private readonly Func<DateTime> now;
    private readonly Action<string, string> writeStateFile;
    private readonly AppLogger? logger;
    private readonly Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
    private DateTime currentDay;
    private bool dirty;
    private bool saveRunning;
    private long lastSaveStartedMs = long.MinValue;

    public AiUserLimiter(AppLogger? logger = null)
        : this(Path.Combine(AppConfig.ConfigDirectory, "ai-user-usage.json"), logger: logger)
    {
    }

    public AiUserLimiter(
        string stateFilePath,
        Func<DateTime>? now = null,
        Action<string, string>? writeStateFile = null,
        AppLogger? logger = null)
    {
        this.stateFilePath = stateFilePath ?? "";
        this.now = now ?? (() => DateTime.Now);
        this.writeStateFile = writeStateFile ?? WriteStateFileAtomic;
        this.logger = logger;
        lock (sync)
        {
            currentDay = LocalDate(this.now());
            LoadStateLocked();
        }
    }

    public bool TryConsume(string user, int maxPerDay)
    {
        if (maxPerDay <= 0)
            return true;
        if (string.IsNullOrWhiteSpace(user))
            return false;

        lock (sync)
        {
            try
            {
                RollDayLocked();
                var count = counts.TryGetValue(user, out var existing) ? existing : 0;
                if (count >= maxPerDay)
                    return false;

                counts[user] = count + 1;
                dirty = true;
            }
            catch (Exception ex)
            {
                logger?.LogException(AiErrorEvent, ex, user);
                return false;
            }
        }

        ScheduleSaveIfDue();
        return true;
    }

    public void Flush()
    {
        SaveState();
    }

    private void ScheduleSaveIfDue()
    {
        if (string.IsNullOrWhiteSpace(stateFilePath))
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
        if (string.IsNullOrWhiteSpace(stateFilePath))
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
                    var countsNode = new JsonObject();
                    foreach (var pair in counts)
                        countsNode[pair.Key] = pair.Value;
                    var state = new JsonObject
                    {
                        ["date"] = CurrentDateString(),
                        ["counts"] = countsNode
                    };
                    json = state.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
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
                writeStateFile(stateFilePath, json);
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

    private static void WriteStateFileAtomic(string path, string json)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    private DateTime LocalDate(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
            value = value.ToLocalTime();
        return value.Date;
    }

    private string CurrentDateString() =>
        currentDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private void RollDayLocked()
    {
        var today = LocalDate(now());
        if (today == currentDay)
            return;

        currentDay = today;
        counts.Clear();
    }

    private void LoadStateLocked()
    {
        counts.Clear();
        if (string.IsNullOrWhiteSpace(stateFilePath))
            return;

        try
        {
            if (!File.Exists(stateFilePath))
                return;

            var json = File.ReadAllText(stateFilePath);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return;
            if (!root.TryGetProperty("date", out var dateElement) ||
                dateElement.ValueKind != JsonValueKind.String ||
                !string.Equals(dateElement.GetString(), CurrentDateString(), StringComparison.Ordinal))
                return;
            if (!root.TryGetProperty("counts", out var countsElement) ||
                countsElement.ValueKind != JsonValueKind.Object)
                return;

            foreach (var property in countsElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Number &&
                    property.Value.TryGetInt32(out var count) &&
                    count > 0 &&
                    !string.IsNullOrWhiteSpace(property.Name))
                    counts[property.Name] = count;
            }
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
            counts.Clear();
        }
    }
}
