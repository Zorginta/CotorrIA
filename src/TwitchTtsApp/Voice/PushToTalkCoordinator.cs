using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public interface IPushToTalkKeyListener : IDisposable
{
    string KeyName { get; }
    bool IsInstalled { get; }
    event Action? KeyPressed;
    event Action? KeyReleased;
    event Action? KeyCancelled;
    void Install();
    void Uninstall();
}

public interface IPushToTalkKeyCapture : IDisposable
{
    Task<KeyCaptureOutcome> CaptureAsync();
}

public interface IPushToTalkRecorder : IDisposable
{
    bool IsRecording { get; }
    double LastDurationSeconds { get; }
    event Action? RecordingStarted;
    event Action<string>? RecordingFinished;
    event Action? RecordingDiscarded;
    event Action<string>? RecordingFailed;
    void SetInputDevice(string? deviceName);
    void Start();
    void Stop();
    void Discard();
}

public sealed record PushToTalkConfiguration(
    bool Enabled,
    string? KeyName,
    string? InputDevice = null);

public sealed class PushToTalkCoordinator : IDisposable
{
    private const string PttErrorEvent = "PTT_FALLO";
    private const string StatusReady = "Listo";
    private const string StatusRecording = "Grabando...";
    private const string KeyHookFailedMessage = "No se pudo iniciar el hook de teclado.";
    private const string KeyRejectedFallbackMessage = "No se pudo usar esa tecla.";

    private readonly object gate = new();
    private readonly object reconcileGate = new();
    private readonly Func<string, IPushToTalkKeyListener> listenerFactory;
    private readonly Func<IPushToTalkKeyCapture> captureFactory;
    private readonly Func<IPushToTalkRecorder> recorderFactory;
    private readonly AppLogger? logger;

    private IPushToTalkRecorder? recorder;
    private IPushToTalkKeyListener? listener;
    private IPushToTalkKeyCapture? capture;
    private bool enabled;
    private string keyName = PushToTalkKey.Default;
    private string inputDevice = "";
    private bool captureInProgress;
    private bool acceptKeyEvents;
    private bool disposed;

    public PushToTalkCoordinator(
        Func<string, IPushToTalkKeyListener>? listenerFactory = null,
        Func<IPushToTalkKeyCapture>? captureFactory = null,
        Func<IPushToTalkRecorder>? recorderFactory = null,
        AppLogger? logger = null)
    {
        this.logger = logger;
        this.listenerFactory = listenerFactory ??
            (key => new GlobalKeyListenerAdapter(key, logger));
        this.captureFactory = captureFactory ??
            (() => new PushToTalkKeyCaptureAdapter(logger));
        this.recorderFactory = recorderFactory ??
            (() => new PushToTalkRecorderAdapter(logger));
    }

    public event Action<string>? StatusChanged;
    public event Action<string>? KeyMessageChanged;
    public event Action<string>? KeyCaptured;
    public event Action? RecordingStarted;
    public event Action<string, double>? RecordingFinished;
    public event Action? RecordingDiscarded;
    public event Action<string>? RecordingFailed;
    public event Action<string>? ErrorMessage;

    public bool IsEnabled
    {
        get
        {
            lock (gate)
                return enabled;
        }
    }

    public string CurrentKeyName
    {
        get
        {
            lock (gate)
                return keyName;
        }
    }

    public bool IsCapturing
    {
        get
        {
            lock (gate)
                return captureInProgress;
        }
    }

    public bool IsRecording
    {
        get
        {
            IPushToTalkRecorder? current;
            lock (gate)
                current = recorder;
            return current?.IsRecording ?? false;
        }
    }

    public void ApplyConfiguration(PushToTalkConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        lock (reconcileGate)
        {
            var normalizedKey = PushToTalkKey.Normalize(configuration.KeyName);
            var normalizedDevice =
                MicrophoneDevices.NormalizeDeviceName(configuration.InputDevice);
            lock (gate)
            {
                if (disposed)
                    return;
                enabled = configuration.Enabled;
                keyName = normalizedKey;
                inputDevice = normalizedDevice;
            }

            var currentRecorder = EnsureRecorderLocked();
            if (currentRecorder is not null)
                SetRecorderInputDevice(currentRecorder, normalizedDevice);

            if (CaptureActiveLocked())
            {
                RemoveListenerLocked();
                return;
            }

            if (!configuration.Enabled)
            {
                RemoveListenerLocked();
                if (currentRecorder is not null)
                    StopRecorder(currentRecorder);
                StatusChanged?.Invoke(StatusReady);
                return;
            }

            ReconcileListenerLocked();
        }
    }

    public void SetInputDevice(string? deviceName)
    {
        var normalizedDevice = MicrophoneDevices.NormalizeDeviceName(deviceName);
        IPushToTalkRecorder? currentRecorder;
        lock (reconcileGate)
        {
            lock (gate)
            {
                if (disposed)
                    return;
                inputDevice = normalizedDevice;
                currentRecorder = recorder;
            }
            if (currentRecorder is not null)
                SetRecorderInputDevice(currentRecorder, normalizedDevice);
        }
    }

    public Task<KeyCaptureOutcome> CaptureKeyAsync() => CaptureKeyCoreAsync(commitKey: true);

    public Task<KeyCaptureOutcome> CaptureKeyPendingAsync() =>
        CaptureKeyCoreAsync(commitKey: false);

    public void CancelKeyCapture()
    {
        IPushToTalkKeyCapture? activeCapture;
        lock (reconcileGate)
        {
            lock (gate)
            {
                if (disposed)
                    return;
                activeCapture = capture;
                if (activeCapture is null)
                    return;
                capture = null;
            }

            DisposeCapture(activeCapture);
        }
    }

    private async Task<KeyCaptureOutcome> CaptureKeyCoreAsync(bool commitKey)
    {
        IPushToTalkKeyCapture activeCapture;
        lock (reconcileGate)
        {
            IPushToTalkKeyListener? oldListener;
            lock (gate)
            {
                if (disposed || captureInProgress || capture is not null)
                {
                    return new KeyCaptureOutcome(
                        KeyCaptureStatus.Cancelled, null, null);
                }
                captureInProgress = true;
                acceptKeyEvents = false;
                oldListener = listener;
                listener = null;
            }

            if (oldListener is not null)
                DisposeListener(oldListener);

            var currentRecorder = EnsureRecorderLocked();
            if (currentRecorder is not null)
                StopRecorder(currentRecorder);

            IPushToTalkKeyCapture? created = null;
            try
            {
                created = captureFactory();
            }
            catch (Exception ex)
            {
                LogError(ex);
            }

            if (created is null)
            {
                lock (gate)
                {
                    capture = null;
                    captureInProgress = false;
                }
                ReconcileListenerLocked();
                KeyMessageChanged?.Invoke(KeyHookFailedMessage);
                return new KeyCaptureOutcome(
                    KeyCaptureStatus.Failed, null, KeyHookFailedMessage);
            }

            activeCapture = created;
            lock (gate)
                capture = activeCapture;
            KeyMessageChanged?.Invoke("");
        }

        KeyCaptureOutcome outcome;
        try
        {
            outcome = await activeCapture.CaptureAsync();
        }
        catch (Exception ex)
        {
            LogError(ex);
            outcome = new KeyCaptureOutcome(
                KeyCaptureStatus.Failed, null, KeyHookFailedMessage);
        }

        KeyCaptureOutcome finalOutcome;
        lock (reconcileGate)
        {
            bool disposedDuringCapture;
            bool ownsCaptureDispose;
            bool currentlyEnabled;
            lock (gate)
            {
                disposedDuringCapture = disposed;
                ownsCaptureDispose = ReferenceEquals(capture, activeCapture);
                if (ownsCaptureDispose)
                    capture = null;
                captureInProgress = false;
                currentlyEnabled = enabled;
            }

            if (ownsCaptureDispose)
                DisposeCapture(activeCapture);

            if (disposedDuringCapture)
            {
                finalOutcome = new KeyCaptureOutcome(
                    KeyCaptureStatus.Cancelled, null, null);
            }
            else
            {
                string? capturedKey = null;
                string? keyMessage;
                switch (outcome.Status)
                {
                    case KeyCaptureStatus.Captured:
                        capturedKey = PushToTalkKey.Normalize(outcome.KeyName);
                        if (commitKey)
                        {
                            lock (gate)
                                keyName = capturedKey;
                        }
                        keyMessage = "";
                        break;
                    case KeyCaptureStatus.Rejected:
                    case KeyCaptureStatus.Failed:
                        keyMessage = outcome.Message ?? KeyRejectedFallbackMessage;
                        break;
                    default:
                        keyMessage = "";
                        break;
                }

                KeyMessageChanged?.Invoke(keyMessage);
                ReconcileListenerLocked();
                if (capturedKey is not null && commitKey)
                    KeyCaptured?.Invoke(capturedKey);
                if (!currentlyEnabled)
                {
                    IPushToTalkRecorder? currentRecorder;
                    lock (gate)
                        currentRecorder = recorder;
                    if (currentRecorder is not null)
                        StopRecorder(currentRecorder);
                    StatusChanged?.Invoke(StatusReady);
                }
                finalOutcome = outcome;
            }
        }

        return finalOutcome;
    }

    public void Dispose()
    {
        lock (reconcileGate)
        {
            IPushToTalkKeyListener? oldListener;
            IPushToTalkKeyCapture? oldCapture;
            IPushToTalkRecorder? oldRecorder;
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                enabled = false;
                captureInProgress = false;
                acceptKeyEvents = false;
                oldCapture = capture;
                capture = null;
                oldListener = listener;
                listener = null;
                oldRecorder = recorder;
                recorder = null;
            }

            if (oldCapture is not null)
                DisposeCapture(oldCapture);
            if (oldListener is not null)
                DisposeListener(oldListener);
            if (oldRecorder is not null)
                DisposeRecorder(oldRecorder);
        }
    }

    private IPushToTalkRecorder? EnsureRecorderLocked()
    {
        lock (gate)
        {
            if (disposed)
                return null;
            if (recorder is not null)
                return recorder;

            IPushToTalkRecorder created;
            try
            {
                created = recorderFactory();
            }
            catch (Exception ex)
            {
                LogError(ex);
                return null;
            }

            created.RecordingStarted += HandleRecordingStarted;
            created.RecordingFinished += HandleRecordingFinished;
            created.RecordingDiscarded += HandleRecordingDiscarded;
            created.RecordingFailed += HandleRecordingFailed;
            recorder = created;
            return created;
        }
    }

    private void ReconcileListenerLocked()
    {
        bool shouldListen;
        string targetKey;
        lock (gate)
        {
            shouldListen = !disposed &&
                enabled &&
                !captureInProgress &&
                capture is null;
            targetKey = keyName;
        }

        IPushToTalkKeyListener? existing;
        lock (gate)
            existing = listener;

        if (existing is not null)
        {
            var matches = existing.IsInstalled &&
                string.Equals(existing.KeyName, targetKey, StringComparison.OrdinalIgnoreCase);
            if (shouldListen && matches)
                return;

            lock (gate)
            {
                if (ReferenceEquals(listener, existing))
                {
                    listener = null;
                    acceptKeyEvents = false;
                }
            }
            DisposeListener(existing);

            if (!shouldListen)
                return;
        }
        else if (!shouldListen)
        {
            return;
        }

        IPushToTalkKeyListener? candidate = null;
        var installed = false;
        var rejected = false;
        string? uiErrorMessage = null;
        try
        {
            candidate = listenerFactory(targetKey);
            candidate.KeyPressed += HandleListenerKeyPressed;
            candidate.KeyReleased += HandleListenerKeyReleased;
            candidate.KeyCancelled += HandleListenerKeyCancelled;
            try
            {
                candidate.Install();
            }
            catch
            {
                UnsubscribeListener(candidate);
                DisposeListener(candidate);
                candidate = null;
                throw;
            }

            lock (gate)
            {
                if (!disposed && enabled && !captureInProgress && capture is null)
                {
                    listener = candidate;
                    acceptKeyEvents = true;
                    installed = true;
                }
                else
                {
                    rejected = true;
                }
            }
        }
        catch (Exception ex)
        {
            LogError(ex);
            uiErrorMessage = $"Push-to-talk: no se pudo activar el atajo ({ex.Message})";
        }

        if (installed)
        {
            StatusChanged?.Invoke(StatusReady);
            return;
        }

        if (candidate is not null)
        {
            UnsubscribeListener(candidate);
            DisposeListener(candidate);
        }

        if (rejected)
            return;

        lock (gate)
        {
            if (listener is null)
                acceptKeyEvents = false;
        }
        StatusChanged?.Invoke(StatusReady);
        if (uiErrorMessage is not null)
        {
            KeyMessageChanged?.Invoke(KeyHookFailedMessage);
            ErrorMessage?.Invoke(uiErrorMessage);
        }
    }

    private void RemoveListenerLocked()
    {
        IPushToTalkKeyListener? oldListener;
        lock (gate)
        {
            oldListener = listener;
            listener = null;
            acceptKeyEvents = false;
        }
        if (oldListener is not null)
            DisposeListener(oldListener);
    }

    private bool CaptureActiveLocked()
    {
        lock (gate)
            return captureInProgress || capture is not null;
    }

    private void SetRecorderInputDevice(IPushToTalkRecorder currentRecorder, string device)
    {
        try
        {
            currentRecorder.SetInputDevice(device);
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void StopRecorder(IPushToTalkRecorder currentRecorder)
    {
        try
        {
            currentRecorder.Stop();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void HandleListenerKeyPressed()
    {
        IPushToTalkRecorder? currentRecorder;
        lock (gate)
        {
            if (disposed || !acceptKeyEvents || captureInProgress || capture is not null)
                return;
            currentRecorder = recorder;
        }
        if (currentRecorder is null)
            return;
        try
        {
            currentRecorder.Start();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void HandleListenerKeyReleased()
    {
        IPushToTalkRecorder? currentRecorder;
        lock (gate)
        {
            if (disposed)
                return;
            currentRecorder = recorder;
        }
        if (currentRecorder is null)
            return;
        try
        {
            currentRecorder.Stop();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void HandleListenerKeyCancelled()
    {
        IPushToTalkRecorder? currentRecorder;
        lock (gate)
        {
            if (disposed)
                return;
            currentRecorder = recorder;
        }
        if (currentRecorder is null)
            return;
        try
        {
            currentRecorder.Discard();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void HandleRecordingStarted()
    {
        if (IsDisposed())
            return;
        StatusChanged?.Invoke(StatusRecording);
        RecordingStarted?.Invoke();
    }

    private void HandleRecordingFinished(string path)
    {
        IPushToTalkRecorder? currentRecorder;
        lock (gate)
        {
            if (disposed)
                return;
            currentRecorder = recorder;
        }
        var durationSeconds = currentRecorder?.LastDurationSeconds ?? 0;
        StatusChanged?.Invoke(StatusReady);
        RecordingFinished?.Invoke(path, durationSeconds);
    }

    private void HandleRecordingDiscarded()
    {
        if (IsDisposed())
            return;
        StatusChanged?.Invoke(StatusReady);
        RecordingDiscarded?.Invoke();
    }

    private void HandleRecordingFailed(string message)
    {
        if (IsDisposed())
            return;
        StatusChanged?.Invoke(StatusReady);
        RecordingFailed?.Invoke(message);
    }

    private bool IsDisposed()
    {
        lock (gate)
            return disposed;
    }

    private void UnsubscribeListener(IPushToTalkKeyListener currentListener)
    {
        currentListener.KeyPressed -= HandleListenerKeyPressed;
        currentListener.KeyReleased -= HandleListenerKeyReleased;
        currentListener.KeyCancelled -= HandleListenerKeyCancelled;
    }

    private void DisposeListener(IPushToTalkKeyListener currentListener)
    {
        try
        {
            currentListener.Dispose();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void DisposeCapture(IPushToTalkKeyCapture currentCapture)
    {
        try
        {
            currentCapture.Dispose();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void DisposeRecorder(IPushToTalkRecorder currentRecorder)
    {
        try
        {
            currentRecorder.Dispose();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void LogError(Exception ex)
    {
        logger?.LogException(PttErrorEvent, ex);
    }
}

internal sealed class GlobalKeyListenerAdapter : IPushToTalkKeyListener
{
    private readonly GlobalKeyListener inner;

    public GlobalKeyListenerAdapter(string? keyName, AppLogger? logger)
    {
        inner = new GlobalKeyListener(keyName, logger: logger);
    }

    public string KeyName => inner.KeyName;
    public bool IsInstalled => inner.IsInstalled;

    public event Action? KeyPressed
    {
        add => inner.KeyPressed += value;
        remove => inner.KeyPressed -= value;
    }

    public event Action? KeyReleased
    {
        add => inner.KeyReleased += value;
        remove => inner.KeyReleased -= value;
    }

    public event Action? KeyCancelled
    {
        add => inner.KeyCancelled += value;
        remove => inner.KeyCancelled -= value;
    }

    public void Install() => inner.Install();
    public void Uninstall() => inner.Uninstall();
    public void Dispose() => inner.Dispose();
}

internal sealed class PushToTalkKeyCaptureAdapter : IPushToTalkKeyCapture
{
    private readonly PushToTalkKeyCapture inner;

    public PushToTalkKeyCaptureAdapter(AppLogger? logger)
    {
        inner = new PushToTalkKeyCapture(logger: logger);
    }

    public Task<KeyCaptureOutcome> CaptureAsync() => inner.CaptureAsync();
    public void Dispose() => inner.Dispose();
}

internal sealed class PushToTalkRecorderAdapter : IPushToTalkRecorder
{
    private readonly PushToTalkRecorder inner;

    public PushToTalkRecorderAdapter(AppLogger? logger)
    {
        inner = new PushToTalkRecorder(logger: logger);
    }

    public bool IsRecording => inner.IsRecording;
    public double LastDurationSeconds => inner.LastDurationSeconds;

    public event Action? RecordingStarted
    {
        add => inner.RecordingStarted += value;
        remove => inner.RecordingStarted -= value;
    }

    public event Action<string>? RecordingFinished
    {
        add => inner.RecordingFinished += value;
        remove => inner.RecordingFinished -= value;
    }

    public event Action? RecordingDiscarded
    {
        add => inner.RecordingDiscarded += value;
        remove => inner.RecordingDiscarded -= value;
    }

    public event Action<string>? RecordingFailed
    {
        add => inner.RecordingFailed += value;
        remove => inner.RecordingFailed -= value;
    }

    public void SetInputDevice(string? deviceName) => inner.SetInputDevice(deviceName);
    public void Start() => inner.Start();
    public void Stop() => inner.Stop();
    public void Discard() => inner.Discard();
    public void Dispose() => inner.Dispose();
}
