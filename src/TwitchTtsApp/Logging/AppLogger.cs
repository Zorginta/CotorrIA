using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace TwitchTtsApp.Logging;

public sealed class AppLogger : IDisposable
{
    private const int MaxFieldLength = 80;
    private const int RetentionDays = 7;
    private const int MaxQueueSize = 10_000;
    private const int FlushTimeoutMs = 2_000;
    private const int MaxDistinctEvents = 200;
    private const string FilePrefix = "cotorria-";
    private const string FileExtension = ".log";
    private const string StartupEvent = "ARRANQUE";
    private const string ShutdownEvent = "CIERRE";

    private static readonly TimeSpan RepetitionWindow = TimeSpan.FromSeconds(60);

    private static readonly Regex LogFileNamePattern = new(
        @"^(?:cotorria|bardeador)-([0-9]{4}-[0-9]{2}-[0-9]{2})\.log$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly string directory;
    private readonly ILogClock clock;
    private readonly ILogFileSystem fileSystem;
    private readonly ConcurrentQueue<LogEntry> queue = new();
    private readonly AutoResetEvent signal = new(false);
    private readonly ManualResetEventSlim idle = new(true);
    private readonly object stateLock = new();
    private readonly object repetitionLock = new();
    private readonly Dictionary<string, EventState> eventStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Thread? writerThread;

    private int queuedCount;
    private bool disposed;
    private bool directoryReady;

    public AppLogger(
        string? directory = null,
        ILogClock? clock = null,
        ILogFileSystem? fileSystem = null)
    {
        this.directory = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(AppConfig.ConfigDirectory, "logs")
            : directory;
        this.clock = clock ?? SystemLogClock.Instance;
        this.fileSystem = fileSystem ?? FileLogFileSystem.Instance;

        try
        {
            var thread = new Thread(WriterLoop)
            {
                IsBackground = true,
                Name = "AppLogger"
            };
            thread.Start();
            writerThread = thread;
        }
        catch
        {
            writerThread = null;
        }
    }

    public void Log(string evento, string? codigo = null, string? usuario = null)
    {
        try
        {
            var now = clock.Now;
            var safeEvent = Sanitize(evento, "EVENTO");
            var repetidos = 0;
            if (!IsExemptEvent(safeEvent)
                && !TryAcceptEvent(safeEvent, now, out repetidos))
            {
                return;
            }

            var entry = new LogEntry(
                GetLogPath(now),
                FormatLine(now, safeEvent, codigo, usuario, repetidos));

            lock (stateLock)
            {
                if (disposed)
                    return;

                if (Volatile.Read(ref queuedCount) >= MaxQueueSize)
                    return;

                var count = Interlocked.Increment(ref queuedCount);
                if (count > MaxQueueSize)
                {
                    Interlocked.Decrement(ref queuedCount);
                    return;
                }

                if (count == 1)
                    idle.Reset();

                queue.Enqueue(entry);
                signal.Set();
            }
        }
        catch
        {
        }
    }

    public void LogException(string evento, Exception ex, string? usuario = null)
    {
        try
        {
            if (ex is null)
                return;

            var typeName = Sanitize(ex.GetType().Name, "Exception");
            var code = GetErrorCode(ex);
            Log(evento, $"{typeName}/{code}", usuario);
        }
        catch
        {
        }
    }

    private static bool IsExemptEvent(string evento) =>
        string.Equals(evento, StartupEvent, StringComparison.OrdinalIgnoreCase)
        || string.Equals(evento, ShutdownEvent, StringComparison.OrdinalIgnoreCase)
        || evento.EndsWith("_MS", StringComparison.OrdinalIgnoreCase);

    private bool TryAcceptEvent(string evento, DateTime now, out int repetidos)
    {
        repetidos = 0;

        lock (repetitionLock)
        {
            if (eventStates.TryGetValue(evento, out var state))
            {
                var elapsed = now - state.LastWritten;
                if (elapsed >= TimeSpan.Zero && elapsed < RepetitionWindow)
                {
                    if (state.Pending < int.MaxValue)
                        eventStates[evento] = state with { Pending = state.Pending + 1 };
                    return false;
                }

                repetidos = state.Pending;
                eventStates[evento] = new EventState(now, 0);
                return true;
            }

            if (eventStates.Count >= MaxDistinctEvents)
            {
                PruneExpiredEvents(now);
                if (eventStates.Count >= MaxDistinctEvents)
                    return true;
            }

            eventStates[evento] = new EventState(now, 0);
            return true;
        }
    }

    private void PruneExpiredEvents(DateTime now)
    {
        List<string>? expired = null;
        foreach (var pair in eventStates)
        {
            var elapsed = now - pair.Value.LastWritten;
            if (elapsed >= RepetitionWindow && pair.Value.Pending == 0)
                (expired ??= new List<string>()).Add(pair.Key);
        }

        if (expired is null)
            return;

        foreach (var key in expired)
            eventStates.Remove(key);
    }

    public void Flush(TimeSpan? timeout = null)
    {
        try
        {
            var wait = timeout ?? TimeSpan.FromMilliseconds(FlushTimeoutMs);
            if (wait < TimeSpan.Zero)
                wait = TimeSpan.Zero;

            if (Volatile.Read(ref queuedCount) == 0)
                return;

            idle.Wait(wait);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        try
        {
            lock (stateLock)
            {
                if (disposed)
                    return;
                disposed = true;
            }

            signal.Set();

            var thread = writerThread;
            var stopped = thread is null || thread.Join(FlushTimeoutMs);
            if (stopped)
            {
                signal.Dispose();
                idle.Dispose();
            }
        }
        catch
        {
        }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }

    private void WriterLoop()
    {
        TryCleanupOldLogs();

        while (true)
        {
            try
            {
                signal.WaitOne();
            }
            catch
            {
                return;
            }

            DrainQueue();

            if (Volatile.Read(ref disposed) && queue.IsEmpty)
                return;
        }
    }

    private void DrainQueue()
    {
        while (queue.TryDequeue(out var entry))
        {
            try
            {
                if (EnsureDirectory())
                {
                    fileSystem.AppendAllText(
                        entry.Path,
                        entry.Line + Environment.NewLine);
                }
            }
            catch
            {
                directoryReady = false;
            }
            finally
            {
                if (Interlocked.Decrement(ref queuedCount) == 0)
                    idle.Set();
            }
        }
    }

    private bool EnsureDirectory()
    {
        if (directoryReady)
            return true;

        try
        {
            fileSystem.CreateDirectory(directory);
            directoryReady = true;
            return true;
        }
        catch
        {
            directoryReady = false;
            return false;
        }
    }

    private void TryCleanupOldLogs()
    {
        try
        {
            var cutoff = clock.Now.Date.AddDays(-RetentionDays);
            var files = fileSystem.EnumerateFiles(directory).ToArray();
            foreach (var path in files)
            {
                try
                {
                    if (ShouldDelete(path, cutoff))
                        fileSystem.Delete(path);
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static bool ShouldDelete(string path, DateTime cutoff)
    {
        var raw = LogFileNamePattern.Match(Path.GetFileName(path));
        if (!raw.Success)
            return false;

        var dateText = raw.Groups[1].Value;
        if (!DateTime.TryParseExact(
                dateText,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var fileDate))
        {
            return false;
        }

        return fileDate.Date < cutoff;
    }

    private string GetLogPath(DateTime now) =>
        Path.Combine(
            directory,
            $"{FilePrefix}{now:yyyy-MM-dd}{FileExtension}");

    private static string FormatLine(
        DateTime now,
        string evento,
        string? codigo,
        string? usuario,
        int repetidos)
    {
        var builder = new StringBuilder(96);
        builder.Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        builder.Append(" | ");
        builder.Append(Sanitize(evento, "EVENTO"));

        var code = Sanitize(codigo);
        if (code.Length > 0)
        {
            builder.Append(" | ");
            builder.Append(code);
        }

        var user = NormalizeUser(usuario);
        if (user.Length > 0)
        {
            builder.Append(" | user=");
            builder.Append(user);
        }

        if (repetidos > 0)
        {
            builder.Append(" | repetidos=");
            builder.Append(repetidos.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static string Sanitize(string? value, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var text = value
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\u2028', ' ')
            .Replace('\u2029', ' ')
            .Replace('|', ' ')
            .Trim();

        if (text.Length == 0)
            return fallback;

        return text.Length <= MaxFieldLength
            ? text
            : text[..MaxFieldLength].TrimEnd();
    }

    private static string NormalizeUser(string? usuario)
    {
        if (string.IsNullOrWhiteSpace(usuario))
            return "";

        var text = usuario
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\u2028', ' ')
            .Replace('\u2029', ' ')
            .Replace('|', ' ')
            .Trim();

        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (!char.IsWhiteSpace(character))
                builder.Append(character);
        }

        var normalized = builder.ToString().TrimStart('@').ToLowerInvariant();
        return normalized.Length <= MaxFieldLength
            ? normalized
            : normalized[..MaxFieldLength];
    }

    private static string GetErrorCode(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: { } status })
            return ((int)status).ToString(CultureInfo.InvariantCulture);

        return ex.HResult.ToString(CultureInfo.InvariantCulture);
    }

    private readonly record struct LogEntry(string Path, string Line);

    private readonly record struct EventState(DateTime LastWritten, int Pending);
}
