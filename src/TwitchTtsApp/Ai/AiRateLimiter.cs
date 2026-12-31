using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TwitchTtsApp.Ai;

public sealed class AiRateLimiter
{
    private const int MinuteWindowSeconds = 60;

    private static readonly TimeZoneInfo PacificZone = ResolvePacificZone();

    private readonly object sync = new();
    private readonly int perMinute;
    private readonly int perDay;
    private readonly string stateFilePath;
    private readonly Func<DateTime> utcNow;
    private readonly Dictionary<string, List<DateTime>> minuteWindows =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> dailyCounts =
        new(StringComparer.OrdinalIgnoreCase);
    private string currentDate = "";

    public AiRateLimiter(
        int perMinute,
        int perDay,
        string stateFilePath,
        Func<DateTime>? utcNow = null)
    {
        this.perMinute = perMinute;
        this.perDay = perDay;
        this.stateFilePath = stateFilePath ?? "";
        this.utcNow = utcNow ?? (() => DateTime.UtcNow);

        lock (sync)
        {
            LoadStateLocked();
        }
    }

    public bool TryAcquire(string providerKey)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
            return false;

        lock (sync)
        {
            var now = utcNow();
            RollDayLocked(now);

            if (perDay > 0 && GetDailyCountLocked(providerKey) >= perDay)
                return false;

            if (!minuteWindows.TryGetValue(providerKey, out var window))
            {
                window = new List<DateTime>();
                minuteWindows[providerKey] = window;
            }

            var cutoff = now.AddSeconds(-MinuteWindowSeconds);
            window.RemoveAll(timestamp => timestamp <= cutoff);

            if (perMinute > 0 && window.Count >= perMinute)
                return false;

            window.Add(now);
            dailyCounts[providerKey] = GetDailyCountLocked(providerKey) + 1;
            SaveStateLocked();
            return true;
        }
    }

    public int UsedToday(string providerKey)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
            return 0;

        lock (sync)
        {
            RollDayLocked(utcNow());
            return GetDailyCountLocked(providerKey);
        }
    }

    private void RollDayLocked(DateTime now)
    {
        var today = CurrentPacificDate(now);
        if (today == currentDate)
            return;

        currentDate = today;
        dailyCounts.Clear();
    }

    private int GetDailyCountLocked(string providerKey) =>
        dailyCounts.TryGetValue(providerKey, out var count) ? count : 0;

    private void LoadStateLocked()
    {
        currentDate = CurrentPacificDate(utcNow());
        dailyCounts.Clear();
        minuteWindows.Clear();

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
                dateElement.GetString() != currentDate)
                return;
            if (!root.TryGetProperty("counts", out var countsElement) ||
                countsElement.ValueKind != JsonValueKind.Object)
                return;

            foreach (var property in countsElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Number &&
                    property.Value.TryGetInt32(out var count) &&
                    count > 0)
                    dailyCounts[property.Name] = count;
            }
        }
        catch (Exception)
        {
            dailyCounts.Clear();
        }
    }

    private void SaveStateLocked()
    {
        if (string.IsNullOrWhiteSpace(stateFilePath))
            return;

        try
        {
            var directory = Path.GetDirectoryName(stateFilePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var counts = new JsonObject();
            foreach (var pair in dailyCounts)
                counts[pair.Key] = pair.Value;
            var state = new JsonObject
            {
                ["date"] = currentDate,
                ["counts"] = counts
            };
            var json = state.ToJsonString();
            var tempPath = stateFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, stateFilePath, overwrite: true);
        }
        catch (Exception)
        {
        }
    }

    private static string CurrentPacificDate(DateTime utc)
    {
        if (utc.Kind == DateTimeKind.Local)
            utc = utc.ToUniversalTime();
        else if (utc.Kind == DateTimeKind.Unspecified)
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);

        var pacific = TimeZoneInfo.ConvertTimeFromUtc(utc, PacificZone);
        return pacific.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolvePacificZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
        }
        catch (Exception)
        {
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        }
        catch (Exception)
        {
        }

        return TimeZoneInfo.CreateCustomTimeZone(
            "PacificFallback",
            TimeSpan.FromHours(-8),
            "Pacific Fallback",
            "Pacific Fallback");
    }
}
