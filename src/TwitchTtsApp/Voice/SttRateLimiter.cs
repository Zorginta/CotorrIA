using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public sealed class SttLimitDecision
{
    private SttLimitDecision(bool allowed, string message)
    {
        Allowed = allowed;
        Message = message;
    }

    public bool Allowed { get; }
    public string Message { get; }

    public static SttLimitDecision Allow() => new(true, "");
    public static SttLimitDecision Deny(string message) => new(false, message);
}

public sealed class SttRateLimiter
{
    public const int DefaultMaxPerMinute = 20;
    public const int DefaultMaxPerDay = 2000;
    private const int MinuteWindowSeconds = 60;
    private const string DiskErrorEvent = "DISCO_FALLO";

    private static readonly TimeZoneInfo PacificZone = ResolvePacificZone();

    private readonly object sync = new();
    private readonly int perMinute;
    private readonly int perDay;
    private readonly string stateFilePath;
    private readonly Func<DateTime> utcNow;
    private readonly AppLogger? logger;
    private readonly List<DateTime> minuteWindow = new();
    private string currentDate = "";
    private int dailyCount;
    private double dailyAudioSeconds;

    public SttRateLimiter(
        int perMinute,
        int perDay,
        string stateFilePath,
        Func<DateTime>? utcNow = null,
        AppLogger? logger = null)
    {
        this.perMinute = perMinute;
        this.perDay = perDay;
        this.stateFilePath = stateFilePath ?? "";
        this.utcNow = utcNow ?? (() => DateTime.UtcNow);
        this.logger = logger;

        lock (sync)
        {
            LoadStateLocked();
        }
    }

    public SttLimitDecision TryAcquire(double audioSeconds, int maxAudioSecondsPerDay)
    {
        lock (sync)
        {
            var now = utcNow();
            RollDayLocked(now);

            if (perDay > 0 && dailyCount >= perDay)
                return SttLimitDecision.Deny(
                    $"Voz a texto: límite diario de {perDay} pedidos alcanzado.");

            var cutoff = now.AddSeconds(-MinuteWindowSeconds);
            minuteWindow.RemoveAll(timestamp => timestamp <= cutoff);
            if (perMinute > 0 && minuteWindow.Count >= perMinute)
                return SttLimitDecision.Deny(
                    $"Voz a texto: límite de {perMinute} pedidos por minuto alcanzado. Esperá un momento.");

            var seconds = double.IsNaN(audioSeconds) || audioSeconds < 0 ? 0 : audioSeconds;
            if (maxAudioSecondsPerDay > 0 &&
                dailyAudioSeconds + seconds > maxAudioSecondsPerDay)
                return SttLimitDecision.Deny(
                    $"Voz a texto: límite diario de audio alcanzado ({maxAudioSecondsPerDay} s).");

            minuteWindow.Add(now);
            dailyCount++;
            dailyAudioSeconds += seconds;
            SaveStateLocked();
            return SttLimitDecision.Allow();
        }
    }

    public int UsedToday
    {
        get
        {
            lock (sync)
            {
                RollDayLocked(utcNow());
                return dailyCount;
            }
        }
    }

    public double AudioSecondsToday
    {
        get
        {
            lock (sync)
            {
                RollDayLocked(utcNow());
                return dailyAudioSeconds;
            }
        }
    }

    private void RollDayLocked(DateTime now)
    {
        var today = CurrentPacificDate(now);
        if (today == currentDate)
            return;

        currentDate = today;
        dailyCount = 0;
        dailyAudioSeconds = 0;
        minuteWindow.Clear();
    }

    private void LoadStateLocked()
    {
        currentDate = CurrentPacificDate(utcNow());
        dailyCount = 0;
        dailyAudioSeconds = 0;
        minuteWindow.Clear();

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
            if (root.TryGetProperty("count", out var countElement) &&
                countElement.ValueKind == JsonValueKind.Number &&
                countElement.TryGetInt32(out var count) &&
                count > 0)
                dailyCount = count;
            if (root.TryGetProperty("audioSeconds", out var secondsElement) &&
                secondsElement.ValueKind == JsonValueKind.Number &&
                secondsElement.TryGetDouble(out var seconds) &&
                seconds > 0)
                dailyAudioSeconds = seconds;
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
            dailyCount = 0;
            dailyAudioSeconds = 0;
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

            var state = new JsonObject
            {
                ["date"] = currentDate,
                ["count"] = dailyCount,
                ["audioSeconds"] = dailyAudioSeconds
            };
            var tempPath = stateFilePath + ".tmp";
            File.WriteAllText(tempPath, state.ToJsonString());
            File.Move(tempPath, stateFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            logger?.LogException(DiskErrorEvent, ex);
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
