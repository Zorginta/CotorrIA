using NAudio.Wave;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp;

public sealed record TtsOutputSelection(int DeviceNumber, string DeviceName);

public sealed record TtsItem(
    string Id,
    string User,
    string Text,
    string? AudioPath,
    DateTime EnqueuedAtUtc,
    int? VolumePercent = null,
    TtsOutputSelection? Output = null);

public interface ITtsQueue
{
    Task AddAsync(
        string user,
        string text,
        CancellationToken cancellationToken,
        bool forceLocalPlayback = false);

    Task AddPreparedAsync(
        string user,
        string text,
        string? audioPath,
        CancellationToken cancellationToken,
        bool forceLocalPlayback = false,
        int? volumePercent = null,
        TtsOutputSelection? output = null);
}

public sealed class TtsQueue : ITtsQueue
{
    private const string TtsErrorEvent = "TTS_FALLO";

    private readonly ConcurrentQueue<TtsItem> queue = new();
    private readonly AppConfig config;
    private readonly TtsEngine engine;
    private readonly AppLogger? logger;
    private readonly object playerLock = new();
    private readonly SemaphoreSlim playbackLock = new(1, 1);
    private IWavePlayer? player;
    private TtsItem? current;
    private CancellationTokenSource? currentPlaybackCts;
    private TaskCompletionSource<bool>? resumeSignal;
    private bool isPaused;

    public TtsQueue(AppConfig config, TtsEngine engine, AppLogger? logger = null)
    {
        this.config = config;
        this.engine = engine;
        this.logger = logger;
    }

    public IReadOnlyCollection<TtsItem> Items => queue.ToArray();

    public TtsItem? Current
    {
        get
        {
            lock (playerLock)
                return current;
        }
    }

    public bool IsPaused
    {
        get
        {
            lock (playerLock)
                return isPaused;
        }
    }

    public event Action<Exception>? PlaybackError;
    public event Action? Cambio;

    public async Task AddAsync(
        string user,
        string text,
        CancellationToken cancellationToken,
        bool forceLocalPlayback = false)
    {
        var sw = Stopwatch.StartNew();
        string? path;
        try
        {
            path = await engine.SynthesizeAsync(text, cancellationToken);
        }
        catch (Exception ex)
        {
            LogTtsMs(sw.ElapsedMilliseconds, ok: false, ex.GetType().Name);
            throw;
        }

        LogTtsMs(sw.ElapsedMilliseconds, ok: true, "None");
        await AddPreparedAsync(user, text, path, cancellationToken, forceLocalPlayback);
    }

    private void LogTtsMs(long elapsedMs, bool ok, string error)
    {
        logger?.Log(
            "TTS_MS",
            $"ms={elapsedMs.ToString(CultureInfo.InvariantCulture)} prov={config.Provider} ok={(ok ? 1 : 0)} err={error}");
    }

    public Task AddPreparedAsync(
        string user,
        string text,
        string? audioPath,
        CancellationToken cancellationToken,
        bool forceLocalPlayback = false,
        int? volumePercent = null,
        TtsOutputSelection? output = null)
    {
        queue.Enqueue(new TtsItem(
            Guid.NewGuid().ToString("N"),
            user,
            text,
            audioPath,
            DateTime.UtcNow,
            volumePercent,
            output));
        RaiseCambio();
        if (config.LocalPlayback || forceLocalPlayback)
            _ = Task.Run(() => PlayQueuedAsync(cancellationToken), cancellationToken);
        return Task.CompletedTask;
    }

    public void Skip()
    {
        CancellationTokenSource? currentCts;
        lock (playerLock)
        {
            currentCts = currentPlaybackCts;
            currentPlaybackCts = null;
            current = null;
            if (player is not null)
            {
                try
                {
                    player.Stop();
                }
                catch
                {
                }
            }
        }

        CancelSafely(currentCts);
        RaiseCambio();
    }

    public void TogglePause()
    {
        TaskCompletionSource<bool>? signal = null;
        lock (playerLock)
        {
            isPaused = !isPaused;
            if (isPaused)
            {
                if (player is WaveOutEvent waveOut &&
                    waveOut.PlaybackState == PlaybackState.Playing)
                {
                    try
                    {
                        waveOut.Pause();
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                if (player is WaveOutEvent waveOut &&
                    waveOut.PlaybackState == PlaybackState.Paused)
                {
                    try
                    {
                        waveOut.Play();
                    }
                    catch
                    {
                    }
                }

                signal = resumeSignal;
                resumeSignal = null;
            }
        }

        signal?.TrySetResult(true);
        RaiseCambio();
    }

    public void Clear()
    {
        while (queue.TryDequeue(out _))
        {
        }

        CancellationTokenSource? currentCts;
        lock (playerLock)
        {
            currentCts = currentPlaybackCts;
            currentPlaybackCts = null;
            current = null;
            if (player is not null)
            {
                try
                {
                    player.Stop();
                }
                catch
                {
                }
            }
        }

        CancelSafely(currentCts);
        RaiseCambio();
    }

    private async Task PlayQueuedAsync(CancellationToken cancellationToken)
    {
        await playbackLock.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                await WaitWhilePausedAsync(cancellationToken);
                if (!queue.TryDequeue(out var item))
                    break;
                var nowUtc = DateTime.UtcNow;
                if (ShouldDiscard(item.EnqueuedAtUtc, nowUtc, config.VoiceMaxAgeSeconds))
                {
                    var waitedMs = (long)(nowUtc - item.EnqueuedAtUtc).TotalMilliseconds;
                    logger?.Log(
                        "COLA_DESCARTE",
                        $"ms={waitedMs.ToString(CultureInfo.InvariantCulture)} limite={config.VoiceMaxAgeSeconds.ToString(CultureInfo.InvariantCulture)}");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(item.AudioPath) || !File.Exists(item.AudioPath))
                    continue;

                using var itemCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                lock (playerLock)
                {
                    current = item;
                    currentPlaybackCts = itemCts;
                }
                RaiseCambio();

                try
                {
                    var waitedMs = (long)(DateTime.UtcNow - item.EnqueuedAtUtc).TotalMilliseconds;
                    logger?.Log(
                        "PLAY_MS",
                        $"ms={waitedMs.ToString(CultureInfo.InvariantCulture)} cola={queue.Count.ToString(CultureInfo.InvariantCulture)}");
                    await PlayItemAsync(item, itemCts.Token);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (OperationCanceledException) when (itemCts.IsCancellationRequested)
                {
                }
                catch (Exception ex)
                {
                    logger?.LogException(TtsErrorEvent, ex, item.User);
                    RaisePlaybackError(ex);
                }
                finally
                {
                    bool currentChanged;
                    lock (playerLock)
                    {
                        if (ReferenceEquals(currentPlaybackCts, itemCts))
                            currentPlaybackCts = null;
                        currentChanged = ReferenceEquals(current, item);
                        if (currentChanged)
                            current = null;
                    }
                    if (currentChanged)
                        RaiseCambio();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            bool currentChanged;
            lock (playerLock)
            {
                currentPlaybackCts = null;
                currentChanged = current is not null;
                current = null;
            }
            playbackLock.Release();
            if (currentChanged)
                RaiseCambio();
        }
    }

    private Task WaitWhilePausedAsync(CancellationToken cancellationToken)
    {
        Task waitTask;
        lock (playerLock)
        {
            if (!isPaused)
                return Task.CompletedTask;
            resumeSignal ??= new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            waitTask = resumeSignal.Task;
        }

        return waitTask.WaitAsync(cancellationToken);
    }

    private static void CancelSafely(CancellationTokenSource? cancellationTokenSource)
    {
        if (cancellationTokenSource is null)
            return;
        try
        {
            cancellationTokenSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void RaiseCambio()
    {
        var handlers = Cambio;
        if (handlers is null)
            return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch
            {
            }
        }
    }

    private void RaisePlaybackError(Exception exception)
    {
        var handlers = PlaybackError;
        if (handlers is null)
            return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<Exception>)handler)(exception);
            }
            catch
            {
            }
        }
    }

    public static bool ShouldDiscard(
        DateTime enqueuedAtUtc,
        DateTime nowUtc,
        int maxAgeSeconds)
    {
        if (maxAgeSeconds <= 0)
            return false;
        return (nowUtc - enqueuedAtUtc).TotalSeconds > maxAgeSeconds;
    }

    private async Task PlayItemAsync(TtsItem item, CancellationToken cancellationToken)
    {
        var volume = Math.Clamp(item.VolumePercent ?? config.VolumePercent, 0, 100) / 100f;
        var deviceNumber = item.Output is { } output
            ? AudioOutputDeviceService.ResolveDeviceNumber(output.DeviceNumber, output.DeviceName)
            : AudioOutputDeviceService.ResolveDeviceNumber(config);
        await using var reader = new AudioFileReader(item.AudioPath!) { Volume = volume };
        var completed = new TaskCompletionSource<StoppedEventArgs>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var waveOut = new WaveOutEvent
        {
            DeviceNumber = deviceNumber
        };
        waveOut.PlaybackStopped += (_, args) =>
        {
            if (args.Exception is null)
                completed.TrySetResult(args);
            else
                completed.TrySetException(args.Exception);
        };

        try
        {
            while (true)
            {
                await WaitWhilePausedAsync(cancellationToken);
                var started = false;
                lock (playerLock)
                {
                    if (!isPaused)
                    {
                        player = waveOut;
                        waveOut.Init(reader);
                        waveOut.Play();
                        started = true;
                    }
                }
                if (started)
                    break;
            }

            await completed.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            lock (playerLock)
            {
                if (ReferenceEquals(player, waveOut))
                    player = null;
            }
            try
            {
                waveOut.Stop();
            }
            catch
            {
            }
            waveOut.Dispose();
        }
    }
}
