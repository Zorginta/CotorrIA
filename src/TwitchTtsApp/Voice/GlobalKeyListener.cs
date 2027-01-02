using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public static class PushToTalkKey
{
    public const string Default = "PAUSE";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Default;
        var text = value.Trim().ToUpperInvariant();
        return TryGetVirtualKey(text, out _) ? text : Default;
    }

    public static string GetDisplayName(string? value)
    {
        var key = Normalize(value);
        return key switch
        {
            "ALTGR" or "RALT" => "AltGr",
            "PAUSE" => "Pause",
            "SCROLLLOCK" => "ScrollLock",
            "PAGEUP" => "PageUp",
            "PAGEDOWN" => "PageDown",
            "CAPSLOCK" => "CapsLock",
            "INSERT" => "Insert",
            "HOME" => "Home",
            "END" => "End",
            "DELETE" => "Delete",
            "BACKSPACE" => "Backspace",
            "PRINTSCREEN" => "PrintScreen",
            "TAB" => "Tab",
            "SPACE" => "Space",
            "ENTER" => "Enter",
            "ESC" or "ESCAPE" => "Esc",
            _ => key
        };
    }

    public static bool TryNormalizeCapturedKey(
        int virtualKey,
        out string keyName,
        out string? rejectionMessage)
    {
        keyName = "";
        rejectionMessage = null;

        if (virtualKey is >= 0x70 and <= 0x87)
        {
            keyName = $"F{virtualKey - 0x70 + 1}";
            return true;
        }

        keyName = virtualKey switch
        {
            0x13 => "PAUSE",
            0x91 => "SCROLLLOCK",
            0x2D => "INSERT",
            0x24 => "HOME",
            0x23 => "END",
            0x21 => "PAGEUP",
            0x22 => "PAGEDOWN",
            0xA5 => "ALTGR",
            _ => ""
        };
        if (keyName.Length > 0)
            return true;

        rejectionMessage = IsWritingKey(virtualKey)
            ? "Esa tecla se activaría al escribir."
            : "Esa tecla no está soportada.";
        return false;
    }

    private static bool IsWritingKey(int virtualKey) =>
        virtualKey is >= 0x41 and <= 0x5A ||
        virtualKey is >= 0x30 and <= 0x39 ||
        virtualKey is 0x20 or 0x0D or 0x09 or 0x08 or 0x2E;

    public static int ToVirtualKey(string? value)
    {
        if (TryGetVirtualKey(Normalize(value), out var virtualKey))
            return virtualKey;
        return TryGetVirtualKey(Default, out var fallback) ? fallback : 0x78;
    }

    public static bool TryGetVirtualKey(string? value, out int virtualKey)
    {
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var text = value.Trim().ToUpperInvariant();
        if (text.Length == 1)
        {
            var c = text[0];
            if (c is >= 'A' and <= 'Z')
            {
                virtualKey = c;
                return true;
            }
            if (c is >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }
        }
        if (text.Length is >= 2 and <= 3 && text[0] == 'F' &&
            int.TryParse(text.AsSpan(1), out var functionNumber) &&
            functionNumber is >= 1 and <= 24 &&
            text[1] != '0')
        {
            virtualKey = 0x70 + functionNumber - 1;
            return true;
        }
        switch (text)
        {
            case "SPACE":
                virtualKey = 0x20;
                return true;
            case "TAB":
                virtualKey = 0x09;
                return true;
            case "ENTER":
                virtualKey = 0x0D;
                return true;
            case "ESC":
            case "ESCAPE":
                virtualKey = 0x1B;
                return true;
            case "BACKSPACE":
                virtualKey = 0x08;
                return true;
            case "INSERT":
                virtualKey = 0x2D;
                return true;
            case "DELETE":
                virtualKey = 0x2E;
                return true;
            case "HOME":
                virtualKey = 0x24;
                return true;
            case "END":
                virtualKey = 0x23;
                return true;
            case "PAGEUP":
                virtualKey = 0x21;
                return true;
            case "PAGEDOWN":
                virtualKey = 0x22;
                return true;
            case "PAUSE":
                virtualKey = 0x13;
                return true;
            case "CAPSLOCK":
                virtualKey = 0x14;
                return true;
            case "SCROLLLOCK":
                virtualKey = 0x91;
                return true;
            case "PRINTSCREEN":
                virtualKey = 0x2C;
                return true;
            case "ALTGR":
            case "RALT":
                virtualKey = 0xA5;
                return true;
            default:
                return false;
        }
    }
}

public interface IKeyboardHookBackend : IDisposable
{
    event Action<int>? KeyDown;
    event Action<int>? KeyUp;
    void Install();
    void Uninstall();
}

public sealed class LowLevelKeyboardHook : IKeyboardHookBackend
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private const string PttErrorEvent = "PTT_FALLO";

    private readonly object gate = new();
    private readonly AppLogger? logger;
    private HookProc? hookProc;
    private IntPtr hookHandle = IntPtr.Zero;
    private bool disposed;

    public LowLevelKeyboardHook(AppLogger? logger = null)
    {
        this.logger = logger;
    }

    public event Action<int>? KeyDown;
    public event Action<int>? KeyUp;

    public void Install()
    {
        lock (gate)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(LowLevelKeyboardHook));
            if (hookHandle != IntPtr.Zero)
                return;
            hookProc = HookCallback;
            hookHandle = SetWindowsHookEx(WhKeyboardLl, hookProc, GetModuleHandle(null), 0);
            if (hookHandle == IntPtr.Zero)
            {
                hookProc = null;
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "No se pudo instalar el atajo global de teclado.");
            }
        }
    }

    public void Uninstall()
    {
        IntPtr handle;
        lock (gate)
        {
            handle = hookHandle;
            hookHandle = IntPtr.Zero;
        }
        if (handle != IntPtr.Zero)
        {
            _ = UnhookWindowsHookEx(handle);
            lock (gate)
            {
                if (hookHandle == IntPtr.Zero)
                    hookProc = null;
            }
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                var message = wParam.ToInt32();
                if (message is WmKeyDown or WmKeyUp or WmSysKeyDown or WmSysKeyUp)
                {
                    var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                    var virtualKey = (int)info.VkCode;
                    if (message is WmKeyDown or WmSysKeyDown)
                        KeyDown?.Invoke(virtualKey);
                    else
                        KeyUp?.Invoke(virtualKey);
                }
            }
            catch (Exception ex)
            {
                logger?.LogException(PttErrorEvent, ex);
            }
        }
        return CallNextHookEx(hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
        }
        Uninstall();
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(
        int idHook,
        HookProc lpfn,
        IntPtr hMod,
        uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(
        IntPtr hook,
        int nCode,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}

public sealed class GlobalKeyListener : IDisposable
{
    private enum KeyEvent
    {
        Press,
        Release,
        Cancel
    }

    private static readonly TimeSpan ConsumerShutdownTimeout = TimeSpan.FromSeconds(2);

    private const string PttErrorEvent = "PTT_FALLO";
    private const int AltGrCancelWindowMs = 300;
    private const int VkControl = 0x11;
    private const int VkLeftControl = 0xA2;
    private const int VkRightAlt = 0xA5;

    private readonly object gate = new();
    private readonly IKeyboardHookBackend backend;
    private readonly int virtualKey;
    private readonly AppLogger? logger;
    private Channel<KeyEvent>? eventChannel;
    private CancellationTokenSource? consumerCts;
    private Task? consumerTask;
    private long altGrPressedTimestamp;
    private bool keyDown;
    private bool keyCancelled;
    private bool installed;
    private bool disposed;

    public GlobalKeyListener(
        string? keyName,
        IKeyboardHookBackend? backend = null,
        AppLogger? logger = null)
    {
        this.logger = logger;
        KeyName = PushToTalkKey.Normalize(keyName);
        virtualKey = PushToTalkKey.ToVirtualKey(KeyName);
        this.backend = backend ?? new LowLevelKeyboardHook(logger);
        this.backend.KeyDown += HandleKeyDown;
        this.backend.KeyUp += HandleKeyUp;
    }

    public event Action? KeyPressed;
    public event Action? KeyReleased;
    public event Action? KeyCancelled;

    public string KeyName { get; }
    public int VirtualKey => virtualKey;
    public bool IsInstalled => installed;

    public void Install()
    {
        lock (gate)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(GlobalKeyListener));
            if (installed)
                return;

            var channel = Channel.CreateUnbounded<KeyEvent>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });
            var cts = new CancellationTokenSource();
            eventChannel = channel;
            consumerCts = cts;
            consumerTask = Task.Run(() => ConsumeEventsAsync(channel.Reader, cts.Token));
            altGrPressedTimestamp = 0;
            keyDown = false;
            keyCancelled = false;
            installed = true;
        }

        try
        {
            backend.Install();
        }
        catch
        {
            Channel<KeyEvent>? channel;
            CancellationTokenSource? cts;
            Task? task;
            lock (gate)
            {
                installed = false;
                altGrPressedTimestamp = 0;
                keyDown = false;
                keyCancelled = false;
                channel = eventChannel;
                eventChannel = null;
                cts = consumerCts;
                consumerCts = null;
                task = consumerTask;
                consumerTask = null;
            }
            ShutdownConsumer(channel, cts, task);
            throw;
        }
    }

    public void Uninstall()
    {
        Channel<KeyEvent>? channel;
        CancellationTokenSource? cts;
        Task? task;
        lock (gate)
        {
            if (!installed)
                return;
            installed = false;
            altGrPressedTimestamp = 0;
            keyDown = false;
            keyCancelled = false;
            channel = eventChannel;
            eventChannel = null;
            cts = consumerCts;
            consumerCts = null;
            task = consumerTask;
            consumerTask = null;
        }

        try
        {
            backend.Uninstall();
        }
        finally
        {
            ShutdownConsumer(channel, cts, task);
        }
    }

    public void Dispose()
    {
        bool wasInstalled;
        Channel<KeyEvent>? channel;
        CancellationTokenSource? cts;
        Task? task;
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            wasInstalled = installed;
            installed = false;
            altGrPressedTimestamp = 0;
            keyDown = false;
            keyCancelled = false;
            channel = eventChannel;
            eventChannel = null;
            cts = consumerCts;
            consumerCts = null;
            task = consumerTask;
            consumerTask = null;
        }

        backend.KeyDown -= HandleKeyDown;
        backend.KeyUp -= HandleKeyUp;
        try
        {
            if (wasInstalled)
                backend.Uninstall();
        }
        finally
        {
            try
            {
                ShutdownConsumer(channel, cts, task);
            }
            finally
            {
                backend.Dispose();
            }
        }
    }

    private void HandleKeyDown(int virtualKeyCode)
    {
        lock (gate)
        {
            if (!installed || disposed)
                return;

            if (virtualKeyCode == virtualKey)
            {
                if (keyDown)
                    return;
                keyDown = true;
                keyCancelled = false;
                altGrPressedTimestamp = virtualKey == VkRightAlt
                    ? Stopwatch.GetTimestamp()
                    : 0;
                eventChannel?.Writer.TryWrite(KeyEvent.Press);
                return;
            }

            if (virtualKey == VkRightAlt &&
                keyDown &&
                !keyCancelled &&
                virtualKeyCode != VkLeftControl &&
                virtualKeyCode != VkControl &&
                Stopwatch.GetElapsedTime(altGrPressedTimestamp).TotalMilliseconds
                    <= AltGrCancelWindowMs)
            {
                keyCancelled = true;
                eventChannel?.Writer.TryWrite(KeyEvent.Cancel);
            }
        }
    }

    private void HandleKeyUp(int virtualKeyCode)
    {
        if (virtualKeyCode != virtualKey)
            return;
        lock (gate)
        {
            if (!installed || disposed || !keyDown)
                return;
            keyDown = false;
            var wasCancelled = keyCancelled;
            keyCancelled = false;
            altGrPressedTimestamp = 0;
            if (!wasCancelled)
                eventChannel?.Writer.TryWrite(KeyEvent.Release);
        }
    }

    private async Task ConsumeEventsAsync(ChannelReader<KeyEvent> reader, CancellationToken token)
    {
        try
        {
            while (await reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                while (!token.IsCancellationRequested && reader.TryRead(out var keyEvent))
                {
                    try
                    {
                        if (keyEvent == KeyEvent.Press)
                            KeyPressed?.Invoke();
                        else if (keyEvent == KeyEvent.Cancel)
                            KeyCancelled?.Invoke();
                        else
                            KeyReleased?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        logger?.LogException(PttErrorEvent, ex);
                    }
                }

                if (token.IsCancellationRequested)
                    return;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ChannelClosedException)
        {
        }
    }

    private static void ShutdownConsumer(
        Channel<KeyEvent>? channel,
        CancellationTokenSource? cts,
        Task? task)
    {
        channel?.Writer.TryComplete();
        cts?.Cancel();
        if (task is null)
            return;
        try
        {
            _ = task.Wait(ConsumerShutdownTimeout);
        }
        catch (AggregateException)
        {
        }
    }
}

public enum KeyCaptureStatus
{
    Captured,
    Cancelled,
    Rejected,
    TimedOut,
    Failed
}

public sealed record KeyCaptureOutcome(
    KeyCaptureStatus Status,
    string? KeyName,
    string? Message);

public sealed class PushToTalkKeyCapture : IDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private const int VkEscape = 0x1B;
    private const int VkLeftControl = 0xA2;
    private const int VkControl = 0x11;
    private const int VkRightAlt = 0xA5;

    private const string PttErrorEvent = "PTT_FALLO";

    private readonly object gate = new();
    private readonly IKeyboardHookBackend backend;
    private readonly TimeSpan timeout;
    private readonly AppLogger? logger;
    private readonly HashSet<int> heldKeys = new();
    private TaskCompletionSource<KeyCaptureOutcome>? completion;
    private System.Threading.Timer? timeoutTimer;
    private bool pendingControl;
    private bool started;
    private bool installed;
    private bool completed;
    private bool disposed;

    public PushToTalkKeyCapture(
        IKeyboardHookBackend? backend = null,
        TimeSpan? timeout = null,
        AppLogger? logger = null)
    {
        this.logger = logger;
        this.backend = backend ?? new LowLevelKeyboardHook(logger);
        this.timeout = timeout ?? DefaultTimeout;
    }

    public Task<KeyCaptureOutcome> CaptureAsync()
    {
        Task<KeyCaptureOutcome> task;
        lock (gate)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(PushToTalkKeyCapture));
            if (started)
                throw new InvalidOperationException("La captura ya fue iniciada.");
            started = true;
            completion = new TaskCompletionSource<KeyCaptureOutcome>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            task = completion.Task;
        }

        timeoutTimer = new System.Threading.Timer(
            _ => Complete(new KeyCaptureOutcome(KeyCaptureStatus.TimedOut, null, null)),
            null,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);
        backend.KeyDown += HandleKeyDown;
        backend.KeyUp += HandleKeyUp;
        try
        {
            backend.Install();
            lock (gate)
            {
                installed = true;
                if (!completed && !disposed)
                    timeoutTimer.Change(timeout, Timeout.InfiniteTimeSpan);
            }
        }
        catch (Exception ex)
        {
            logger?.LogException(PttErrorEvent, ex);
            timeoutTimer.Dispose();
            timeoutTimer = null;
            backend.KeyDown -= HandleKeyDown;
            backend.KeyUp -= HandleKeyUp;
            Complete(new KeyCaptureOutcome(
                KeyCaptureStatus.Failed,
                null,
                "No se pudo iniciar el hook de teclado."));
        }
        return task;
    }

    private void HandleKeyDown(int virtualKey)
    {
        KeyCaptureOutcome? outcome = null;
        lock (gate)
        {
            if (completed || disposed)
                return;
            if (!heldKeys.Add(virtualKey))
                return;

            if (virtualKey == VkEscape)
            {
                outcome = new KeyCaptureOutcome(KeyCaptureStatus.Cancelled, null, null);
            }
            else if (virtualKey == VkLeftControl || virtualKey == VkControl)
            {
                // AltGr en Windows llega como Ctrl izquierdo falso seguido de Alt derecho.
                // Se espera un instante sin resolver Ctrl para poder reconocer AltGr.
                pendingControl = true;
                return;
            }
            else if (virtualKey == VkRightAlt)
            {
                pendingControl = false;
                outcome = new KeyCaptureOutcome(KeyCaptureStatus.Captured, "ALTGR", null);
            }
            else
            {
                pendingControl = false;
                if (PushToTalkKey.TryNormalizeCapturedKey(
                        virtualKey, out var keyName, out var rejectionMessage))
                {
                    outcome = new KeyCaptureOutcome(
                        KeyCaptureStatus.Captured,
                        PushToTalkKey.Normalize(keyName),
                        null);
                }
                else
                {
                    outcome = new KeyCaptureOutcome(
                        KeyCaptureStatus.Rejected, null, rejectionMessage);
                }
            }
        }

        if (outcome is not null)
            Complete(outcome);
    }

    private void HandleKeyUp(int virtualKey)
    {
        KeyCaptureOutcome? outcome = null;
        lock (gate)
        {
            if (completed || disposed)
                return;
            heldKeys.Remove(virtualKey);
            if ((virtualKey == VkLeftControl || virtualKey == VkControl) && pendingControl)
            {
                pendingControl = false;
                outcome = new KeyCaptureOutcome(
                    KeyCaptureStatus.Rejected,
                    null,
                    "Esa tecla no está soportada.");
            }
        }

        if (outcome is not null)
            Complete(outcome);
    }

    private void Complete(KeyCaptureOutcome outcome)
    {
        TaskCompletionSource<KeyCaptureOutcome>? source;
        System.Threading.Timer? timer;
        lock (gate)
        {
            if (completed || disposed)
                return;
            completed = true;
            source = completion;
            timer = timeoutTimer;
            timeoutTimer = null;
        }

        timer?.Dispose();
        backend.KeyDown -= HandleKeyDown;
        backend.KeyUp -= HandleKeyUp;
        source?.TrySetResult(outcome);
    }

    public void Dispose()
    {
        bool wasInstalled;
        TaskCompletionSource<KeyCaptureOutcome>? source;
        System.Threading.Timer? timer;
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            wasInstalled = installed;
            installed = false;
            source = completion;
            completion = null;
            timer = timeoutTimer;
            timeoutTimer = null;
        }

        timer?.Dispose();
        backend.KeyDown -= HandleKeyDown;
        backend.KeyUp -= HandleKeyUp;
        try
        {
            if (wasInstalled)
                backend.Uninstall();
        }
        catch (Exception)
        {
        }
        finally
        {
            backend.Dispose();
        }

        source?.TrySetResult(new KeyCaptureOutcome(
            KeyCaptureStatus.Cancelled, null, null));
    }
}
