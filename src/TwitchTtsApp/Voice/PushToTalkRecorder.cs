using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public sealed class MicrophoneDataEventArgs : EventArgs
{
    public MicrophoneDataEventArgs(byte[] buffer, int bytesRecorded)
    {
        Buffer = buffer;
        BytesRecorded = bytesRecorded;
    }

    public byte[] Buffer { get; }
    public int BytesRecorded { get; }
}

public sealed class MicrophoneStoppedEventArgs : EventArgs
{
    public MicrophoneStoppedEventArgs(Exception? error) => Error = error;

    public Exception? Error { get; }
}

public interface IMicrophoneCapture : IDisposable
{
    event EventHandler<MicrophoneDataEventArgs>? DataAvailable;
    event EventHandler<MicrophoneStoppedEventArgs>? Stopped;
    void Start();
    void Stop();
}

public sealed record MicrophoneDeviceInfo(
    int DeviceNumber,
    string Name,
    string FullName = "",
    bool IsTruncated = false)
{
    public string DisplayName =>
        string.IsNullOrWhiteSpace(FullName) ? Name : FullName;
}

public sealed record MicrophoneOption(
    string DisplayName,
    string DeviceName,
    bool Disponible = true);

public static class MicrophoneDevices
{
    public const int MaxNameLength = 31;

    public static IReadOnlyList<MicrophoneDeviceInfo> GetInputDevices() =>
        GetInputDevices(EnumerateWinMmDevices, EnumerateActiveCaptureNames);

    public static IReadOnlyList<MicrophoneDeviceInfo> GetInputDevices(
        Func<IReadOnlyList<MicrophoneDeviceInfo>> winMmEnumerator,
        Func<IReadOnlyList<string>> fullNameEnumerator,
        Action<Exception>? onEnumeratorError = null)
    {
        ArgumentNullException.ThrowIfNull(winMmEnumerator);
        ArgumentNullException.ThrowIfNull(fullNameEnumerator);

        var shortDevices = new List<MicrophoneDeviceInfo>();
        try
        {
            var enumerated = winMmEnumerator();
            if (enumerated is not null)
            {
                foreach (var device in enumerated)
                {
                    if (device is null)
                        continue;
                    var originalName = device.Name ?? "";
                    var name = NormalizeDeviceName(originalName);
                    if (name.Length == 0)
                        continue;
                    var isTruncated = device.IsTruncated ||
                        originalName.Length == MaxNameLength;
                    shortDevices.Add(new MicrophoneDeviceInfo(
                        device.DeviceNumber,
                        name,
                        IsTruncated: isTruncated));
                }
            }
        }
        catch (Exception ex)
        {
            onEnumeratorError?.Invoke(ex);
            return shortDevices;
        }

        var fullNames = new List<string>();
        try
        {
            var enumeratedFullNames = fullNameEnumerator();
            if (enumeratedFullNames is not null)
            {
                foreach (var fullName in enumeratedFullNames)
                {
                    var name = NormalizeDeviceName(fullName);
                    if (name.Length > 0)
                        fullNames.Add(name);
                }
            }
        }
        catch (Exception ex)
        {
            onEnumeratorError?.Invoke(ex);
            fullNames.Clear();
        }

        return CombineNames(shortDevices, fullNames);
    }

    private static IReadOnlyList<MicrophoneDeviceInfo> EnumerateWinMmDevices()
    {
        var devices = new List<MicrophoneDeviceInfo>();
        int count;
        try
        {
            count = WaveInEvent.DeviceCount;
        }
        catch (Exception)
        {
            return devices;
        }

        for (var index = 0; index < count; index++)
        {
            try
            {
                var capabilities = WaveInEvent.GetCapabilities(index);
                var productName = capabilities.ProductName ?? "";
                var isFallback = string.IsNullOrWhiteSpace(productName);
                var name = isFallback
                    ? $"Micrófono {index + 1}"
                    : productName.Trim();
                var isTruncated = !isFallback &&
                    productName.Length == MaxNameLength;
                devices.Add(new MicrophoneDeviceInfo(
                    index,
                    name,
                    IsTruncated: isTruncated));
            }
            catch (Exception)
            {
            }
        }
        return devices;
    }

    private static IReadOnlyList<string> EnumerateActiveCaptureNames()
    {
        var names = new List<string>();
        using var enumerator = new MMDeviceEnumerator();
        var devices = enumerator.EnumerateAudioEndPoints(
            DataFlow.Capture,
            DeviceState.Active);
        foreach (var device in devices)
        {
            using (device)
            {
                var name = NormalizeDeviceName(device.FriendlyName);
                if (name.Length > 0)
                    names.Add(name);
            }
        }
        return names;
    }

    private static IReadOnlyList<MicrophoneDeviceInfo> CombineNames(
        IReadOnlyList<MicrophoneDeviceInfo> shortDevices,
        IReadOnlyList<string> fullNames)
    {
        var matchesByShort = new List<int>[shortDevices.Count];
        var matchesByFull = new List<int>[fullNames.Count];
        for (var i = 0; i < shortDevices.Count; i++)
            matchesByShort[i] = [];
        for (var j = 0; j < fullNames.Count; j++)
            matchesByFull[j] = [];

        for (var i = 0; i < shortDevices.Count; i++)
        {
            var shortName = shortDevices[i].Name;
            for (var j = 0; j < fullNames.Count; j++)
            {
                if (!NameMatches(
                        shortName,
                        shortDevices[i].IsTruncated,
                        fullNames[j]))
                    continue;
                matchesByShort[i].Add(j);
                matchesByFull[j].Add(i);
            }
        }

        var result = new List<MicrophoneDeviceInfo>(shortDevices.Count);
        for (var i = 0; i < shortDevices.Count; i++)
        {
            var device = shortDevices[i];
            var fullName = "";
            if (matchesByShort[i].Count == 1)
            {
                var matchedFullIndex = matchesByShort[i][0];
                if (matchesByFull[matchedFullIndex].Count == 1)
                    fullName = fullNames[matchedFullIndex];
            }
            result.Add(new MicrophoneDeviceInfo(
                device.DeviceNumber,
                device.Name,
                fullName,
                device.IsTruncated));
        }
        return result;
    }

    private static bool NameMatches(
        string shortName,
        bool isTruncated,
        string fullName)
    {
        if (string.IsNullOrWhiteSpace(shortName) || string.IsNullOrWhiteSpace(fullName))
            return false;
        if (shortName.Equals(fullName, StringComparison.OrdinalIgnoreCase))
            return true;
        return isTruncated &&
               fullName.StartsWith(shortName, StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeDeviceName(string? value) => (value ?? "").Trim();

    public static MicrophoneDeviceInfo? FindDevice(
        string? savedName,
        IReadOnlyList<MicrophoneDeviceInfo> devices)
    {
        var rawSaved = savedName ?? "";
        var savedIsTruncated = rawSaved.Length == MaxNameLength;
        var wanted = NormalizeDeviceName(rawSaved);
        if (wanted.Length == 0 || devices is null)
            return null;

        foreach (var device in devices)
        {
            if (device is null)
                continue;
            var fullName = NormalizeDeviceName(device.FullName);
            if (fullName.Length > 0 &&
                fullName.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                return device;
        }

        foreach (var device in devices)
        {
            if (device is null)
                continue;
            if (NormalizeDeviceName(device.Name)
                .Equals(wanted, StringComparison.OrdinalIgnoreCase))
                return device;
        }

        foreach (var device in devices)
        {
            if (device is null)
                continue;
            if (PrefixMatchesSaved(wanted, savedIsTruncated, device))
                return device;
        }
        return null;
    }

    public static int ResolveDeviceNumber(
        string? savedName,
        IReadOnlyList<MicrophoneDeviceInfo> devices) =>
        FindDevice(savedName, devices)?.DeviceNumber ?? -1;

    private static bool PrefixMatchesSaved(
        string savedName,
        bool savedIsTruncated,
        MicrophoneDeviceInfo device)
    {
        var shortName = NormalizeDeviceName(device.Name);
        var fullName = NormalizeDeviceName(device.FullName);
        if (shortName.Length == 0)
            return false;

        if (savedIsTruncated &&
            fullName.Length > 0 &&
            fullName.StartsWith(savedName, StringComparison.OrdinalIgnoreCase))
            return true;

        if (device.IsTruncated &&
            savedName.StartsWith(shortName, StringComparison.OrdinalIgnoreCase) &&
            (fullName.Length == 0 ||
             fullName.Equals(savedName, StringComparison.OrdinalIgnoreCase)))
            return true;

        return false;
    }
}

public static class MicrophoneSelection
{
    public const string DefaultDisplayName = "Predeterminado de Windows";

    public static (IReadOnlyList<MicrophoneOption> Options, MicrophoneOption Selected)
        BuildOptions(
            IReadOnlyList<MicrophoneDeviceInfo>? devices,
            string? savedName)
    {
        var options = new List<MicrophoneOption>
        {
            new(DefaultDisplayName, "")
        };
        var deviceOptions =
            new List<(MicrophoneDeviceInfo Device, MicrophoneOption Option)>();
        if (devices is not null)
        {
            foreach (var device in devices)
            {
                if (device is null)
                    continue;
                var displayName = device.DisplayName;
                var option = new MicrophoneOption(displayName, displayName);
                options.Add(option);
                deviceOptions.Add((device, option));
            }
        }

        var saved = MicrophoneDevices.NormalizeDeviceName(savedName);
        var selected = options[0];
        if (saved.Length > 0)
        {
            var match = MicrophoneDevices.FindDevice(
                saved,
                devices ?? Array.Empty<MicrophoneDeviceInfo>());
            if (match is null)
            {
                selected = new MicrophoneOption($"(no encontrado) {saved}", saved, false);
                options.Add(selected);
            }
            else
            {
                foreach (var pair in deviceOptions)
                {
                    if (pair.Device.DeviceNumber == match.DeviceNumber)
                    {
                        selected = pair.Option;
                        break;
                    }
                }
            }
        }

        return (options, selected);
    }

    public static bool TryPrepareSave(
        bool changed,
        MicrophoneOption? selected,
        string? currentName,
        out string finalName)
    {
        finalName = currentName ?? "";
        if (!changed)
            return true;
        if (selected is null)
            return false;
        finalName = MicrophoneDevices.NormalizeDeviceName(selected.DeviceName);
        return true;
    }
}

public sealed class WaveInMicrophoneCapture : IMicrophoneCapture
{
    private readonly object gate = new();
    private readonly string? inputDeviceName;
    private WaveInEvent? device;
    private bool disposed;

    public WaveInMicrophoneCapture()
        : this(null)
    {
    }

    public WaveInMicrophoneCapture(string? deviceName)
    {
        inputDeviceName = MicrophoneDevices.NormalizeDeviceName(deviceName);
    }

    public event EventHandler<MicrophoneDataEventArgs>? DataAvailable;
    public event EventHandler<MicrophoneStoppedEventArgs>? Stopped;

    public void Start()
    {
        WaveInEvent created;
        lock (gate)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(WaveInMicrophoneCapture));
            if (device is not null)
                throw new InvalidOperationException("Ya hay una captura de micrófono en curso.");

            var deviceNumber = MicrophoneDevices.ResolveDeviceNumber(
                inputDeviceName,
                MicrophoneDevices.GetInputDevices());
            created = new WaveInEvent
            {
                DeviceNumber = deviceNumber,
                WaveFormat = new WaveFormat(
                    PushToTalkRecorder.SampleRate,
                    PushToTalkRecorder.BitsPerSample,
                    PushToTalkRecorder.Channels),
                BufferMilliseconds = 100,
                NumberOfBuffers = 3
            };
            created.DataAvailable += HandleDataAvailable;
            created.RecordingStopped += HandleRecordingStopped;
            device = created;
        }

        try
        {
            created.StartRecording();
        }
        catch
        {
            lock (gate)
            {
                if (ReferenceEquals(device, created))
                    device = null;
            }
            created.DataAvailable -= HandleDataAvailable;
            created.RecordingStopped -= HandleRecordingStopped;
            created.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        WaveInEvent? current;
        lock (gate)
            current = device;
        if (current is null)
            return;
        current.StopRecording();
    }

    private void HandleDataAvailable(object? sender, WaveInEventArgs e)
    {
        DataAvailable?.Invoke(this, new MicrophoneDataEventArgs(e.Buffer, e.BytesRecorded));
    }

    private void HandleRecordingStopped(object? sender, StoppedEventArgs e)
    {
        WaveInEvent? current = null;
        lock (gate)
        {
            if (ReferenceEquals(device, sender))
            {
                current = device;
                device = null;
            }
        }
        if (current is not null)
        {
            current.DataAvailable -= HandleDataAvailable;
            current.RecordingStopped -= HandleRecordingStopped;
            current.Dispose();
        }
        Stopped?.Invoke(this, new MicrophoneStoppedEventArgs(e.Exception));
    }

    public void Dispose()
    {
        WaveInEvent? current;
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            current = device;
            device = null;
        }
        if (current is null)
            return;
        current.DataAvailable -= HandleDataAvailable;
        current.RecordingStopped -= HandleRecordingStopped;
        try
        {
            current.StopRecording();
        }
        catch
        {
        }
        current.Dispose();
    }
}

public sealed class PushToTalkRecorder : IDisposable
{
    public const int SampleRate = 16000;
    public const int BitsPerSample = 16;
    public const int Channels = 1;
    public const double MinDurationSeconds = 0.5;
    public const double MaxDurationSeconds = 30.0;

    private const string PttErrorEvent = "PTT_FALLO";

    private enum RecorderState
    {
        Idle,
        Recording,
        Stopping
    }

    private readonly object gate = new();
    private readonly Func<string?, IMicrophoneCapture> captureFactory;
    private readonly string tempDirectory;
    private readonly AppLogger? logger;
    private RecorderState state = RecorderState.Idle;
    private IMicrophoneCapture? capture;
    private WaveFileWriter? writer;
    private Timer? maxDurationTimer;
    private string? currentPath;
    private string inputDeviceName = "";
    private long startedTimestamp;
    private double pendingDuration;
    private bool pendingTooShort;
    private bool pendingDiscard;
    private Exception? writeError;
    private bool disposed;

    public PushToTalkRecorder(
        Func<IMicrophoneCapture>? captureFactory = null,
        string? tempDirectory = null,
        AppLogger? logger = null)
    {
        this.logger = logger;
        this.captureFactory = captureFactory is null
            ? deviceName => new WaveInMicrophoneCapture(deviceName)
            : _ => captureFactory();
        this.tempDirectory = tempDirectory ?? TempDirectory;
    }

    public void SetInputDevice(string? deviceName)
    {
        lock (gate)
            inputDeviceName = MicrophoneDevices.NormalizeDeviceName(deviceName);
    }

    public static string TempDirectory =>
        Path.Combine(AppConfig.ConfigDirectory, "tmp");

    public event Action? RecordingStarted;
    public event Action<string>? RecordingFinished;
    public event Action? RecordingDiscarded;
    public event Action<string>? RecordingFailed;

    public bool IsRecording
    {
        get
        {
            lock (gate)
                return state == RecorderState.Recording;
        }
    }

    public double LastDurationSeconds { get; private set; }

    public static void CleanupTempFiles() => CleanupTempFiles(TempDirectory);

    public static void CleanupTempFiles(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
                return;
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Start()
    {
        var started = false;
        string? error = null;

        lock (gate)
        {
            if (disposed || state != RecorderState.Idle)
                return;

            state = RecorderState.Recording;
            pendingDuration = 0;
            pendingTooShort = false;
            pendingDiscard = false;
            writeError = null;
            currentPath = Path.Combine(
                tempDirectory,
                $"ptt_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.wav");
            startedTimestamp = Stopwatch.GetTimestamp();

            IMicrophoneCapture? createdCapture = null;
            try
            {
                Directory.CreateDirectory(tempDirectory);
                writer = new WaveFileWriter(
                    currentPath,
                    new WaveFormat(SampleRate, BitsPerSample, Channels));
                createdCapture = captureFactory(inputDeviceName);
                createdCapture.DataAvailable += HandleDataAvailable;
                createdCapture.Stopped += HandleCaptureStopped;
                capture = createdCapture;
                maxDurationTimer = new Timer(
                    HandleMaxDuration,
                    null,
                    TimeSpan.FromSeconds(MaxDurationSeconds),
                    Timeout.InfiniteTimeSpan);
                createdCapture.Start();
                started = true;
            }
            catch (Exception ex)
            {
                logger?.LogException(PttErrorEvent, ex);
                error = $"Micrófono: no se pudo iniciar la grabación ({ex.Message})";
                AbortLocked(createdCapture);
            }
        }

        if (started)
            RecordingStarted?.Invoke();
        else if (error is not null)
            RecordingFailed?.Invoke(error);
    }

    public void Stop()
    {
        RequestStop(autoStop: false, discard: false);
    }

    public void Discard()
    {
        RequestStop(autoStop: false, discard: true);
    }

    private void HandleMaxDuration(object? state)
    {
        RequestStop(autoStop: true, discard: false);
    }

    private void RequestStop(bool autoStop, bool discard)
    {
        IMicrophoneCapture? activeCapture;
        double duration;

        lock (gate)
        {
            if (disposed || state != RecorderState.Recording)
                return;
            state = RecorderState.Stopping;
            DisposeTimerLocked();
            duration = Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds;
            if (autoStop && duration > MaxDurationSeconds)
                duration = MaxDurationSeconds;
            pendingDuration = duration;
            pendingTooShort = !autoStop && !discard && duration < MinDurationSeconds;
            pendingDiscard = discard;
            activeCapture = capture;
        }

        if (activeCapture is null)
            return;

        try
        {
            activeCapture.Stop();
        }
        catch (Exception ex)
        {
            CompleteWithError(ex);
        }
    }

    private void CompleteWithError(Exception ex)
    {
        string? path;
        lock (gate)
        {
            if (state == RecorderState.Idle)
                return;
            DisposeTimerLocked();
            UnsubscribeAndDisposeCaptureLocked();
            DisposeWriterLocked();
            path = currentPath;
            currentPath = null;
            state = RecorderState.Idle;
            pendingDiscard = false;
            writeError = null;
        }
        if (path is not null)
            TryDelete(path);
        logger?.LogException(PttErrorEvent, ex);
        RecordingFailed?.Invoke($"Micrófono: falló la grabación ({ex.Message})");
    }

    private void HandleDataAvailable(object? sender, MicrophoneDataEventArgs e)
    {
        lock (gate)
        {
            if (writer is null || writeError is not null || e.BytesRecorded <= 0)
                return;
            try
            {
                writer.Write(e.Buffer, 0, e.BytesRecorded);
            }
            catch (Exception ex)
            {
                logger?.LogException(PttErrorEvent, ex);
                writeError = ex;
            }
        }
    }

    private void HandleCaptureStopped(object? sender, MicrophoneStoppedEventArgs e)
    {
        string? path;
        var finished = false;
        var discarded = false;
        string? error = null;
        var duration = 0.0;

        lock (gate)
        {
            if (state == RecorderState.Idle)
                return;

            if (state == RecorderState.Recording)
            {
                duration = Stopwatch.GetElapsedTime(startedTimestamp).TotalSeconds;
                error = "Micrófono: la grabación se cortó " +
                    $"({e.Error?.Message ?? "sin dispositivo"})";
            }
            else
            {
                duration = pendingDuration;
                if (e.Error is not null)
                    error = $"Micrófono: falló la grabación ({e.Error.Message})";
                else if (writeError is not null)
                    error = $"Micrófono: no se pudo guardar el audio ({writeError.Message})";
                else if (pendingTooShort || pendingDiscard)
                    discarded = true;
            }

            DisposeTimerLocked();
            UnsubscribeAndDisposeCaptureLocked();
            Exception? disposeError = null;
            try
            {
                DisposeWriterLocked();
            }
            catch (Exception ex)
            {
                logger?.LogException(PttErrorEvent, ex);
                disposeError = ex;
            }
            if (disposeError is not null && error is null)
                error = $"Micrófono: no se pudo cerrar el archivo de audio ({disposeError.Message})";

            path = currentPath;
            currentPath = null;
            var deleteFile = error is not null || discarded;
            state = RecorderState.Idle;
            pendingDiscard = false;
            writeError = null;

            if (deleteFile && path is not null)
                TryDelete(path);

            if (error is null && !discarded && path is not null)
            {
                LastDurationSeconds = duration;
                finished = true;
            }
        }

        if (error is not null)
            RecordingFailed?.Invoke(error);
        else if (discarded)
            RecordingDiscarded?.Invoke();
        else if (finished)
            RecordingFinished?.Invoke(path!);
    }

    private void AbortLocked(IMicrophoneCapture? fallbackCapture)
    {
        DisposeTimerLocked();
        var activeCapture = capture ?? fallbackCapture;
        capture = null;
        if (activeCapture is not null)
        {
            activeCapture.DataAvailable -= HandleDataAvailable;
            activeCapture.Stopped -= HandleCaptureStopped;
            try
            {
                activeCapture.Dispose();
            }
            catch
            {
            }
        }
        try
        {
            DisposeWriterLocked();
        }
        catch
        {
        }
        var path = currentPath;
        currentPath = null;
        state = RecorderState.Idle;
        pendingDiscard = false;
        writeError = null;
        if (path is not null)
            TryDelete(path);
    }

    private void UnsubscribeAndDisposeCaptureLocked()
    {
        var activeCapture = capture;
        capture = null;
        if (activeCapture is null)
            return;
        activeCapture.DataAvailable -= HandleDataAvailable;
        activeCapture.Stopped -= HandleCaptureStopped;
        try
        {
            activeCapture.Dispose();
        }
        catch
        {
        }
    }

    private void DisposeWriterLocked()
    {
        var activeWriter = writer;
        writer = null;
        activeWriter?.Dispose();
    }

    private void DisposeTimerLocked()
    {
        var timer = maxDurationTimer;
        maxDurationTimer = null;
        timer?.Dispose();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        string? path;
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            DisposeTimerLocked();
            var activeCapture = capture;
            capture = null;
            if (activeCapture is not null)
            {
                activeCapture.DataAvailable -= HandleDataAvailable;
                activeCapture.Stopped -= HandleCaptureStopped;
                try
                {
                    activeCapture.Stop();
                }
                catch
                {
                }
                try
                {
                    activeCapture.Dispose();
                }
                catch
                {
                }
            }
            try
            {
                DisposeWriterLocked();
            }
            catch
            {
            }
            path = currentPath;
            currentPath = null;
            state = RecorderState.Idle;
        }
        if (path is not null)
            TryDelete(path);
    }
}
