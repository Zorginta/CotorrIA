using System.Text.Json;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp;

public enum TtsVoiceTestResult
{
    Exito,
    Cancelado,
    Error,
    Ocupado
}

public sealed class TtsVoiceTestRunner : IDisposable
{
    public const string FixedText = "Hola, esta es una prueba de voz.";
    private const string ErrorEvent = "VOZ_PROBAR";

    private readonly AppLogger? logger;
    private readonly Func<AppConfig, AppConfig.AwsSecret, string, CancellationToken, Task<string?>> synthesize;
    private readonly Func<string, int?, TtsOutputSelection?, CancellationToken, Task> enqueuePrepared;
    private readonly object activeLock = new();
    private CancellationTokenSource? active;
    private int running;
    private int disposed;

    public TtsVoiceTestRunner(
        AppLogger? logger,
        Func<AppConfig, AppConfig.AwsSecret, string, CancellationToken, Task<string?>> synthesize,
        Func<string, int?, TtsOutputSelection?, CancellationToken, Task> enqueuePrepared)
    {
        this.logger = logger;
        this.synthesize = synthesize ?? throw new ArgumentNullException(nameof(synthesize));
        this.enqueuePrepared =
            enqueuePrepared ?? throw new ArgumentNullException(nameof(enqueuePrepared));
    }

    public static AppConfig CopyConfig(AppConfig source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var json = JsonSerializer.Serialize(source);
        var copy = JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
        copy.TtsFallbackEnabled = false;
        copy.TtsFallbackProviders = [];
        return copy;
    }

    public static AppConfig.AwsSecret CopySecret(AppConfig.AwsSecret source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var json = JsonSerializer.Serialize(source);
        return JsonSerializer.Deserialize<AppConfig.AwsSecret>(json) ?? new AppConfig.AwsSecret();
    }

    public void Cancel()
    {
        CancellationTokenSource? source;
        lock (activeLock)
            source = active;
        if (source is null)
            return;
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public async Task<TtsVoiceTestResult> RunAsync(
        AppConfig config,
        AppConfig.AwsSecret secret,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(secret);
        if (Volatile.Read(ref disposed) != 0)
            return TtsVoiceTestResult.Cancelado;
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            return TtsVoiceTestResult.Ocupado;

        CancellationTokenSource? linked = null;
        try
        {
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (activeLock)
            {
                if (Volatile.Read(ref disposed) != 0)
                    return TtsVoiceTestResult.Cancelado;
                active = linked;
            }

            config.TtsFallbackEnabled = false;
            config.TtsFallbackProviders = [];
            var path = await synthesize(config, secret, FixedText, linked.Token)
                .ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path))
                return TtsVoiceTestResult.Error;
            await enqueuePrepared(
                    path,
                    config.VolumePercent,
                    new TtsOutputSelection(
                        config.AudioOutputDeviceNumber,
                        config.AudioOutputDeviceName),
                    CancellationToken.None)
                .ConfigureAwait(false);
            return TtsVoiceTestResult.Exito;
        }
        catch (OperationCanceledException) when (
            linked?.IsCancellationRequested == true || cancellationToken.IsCancellationRequested)
        {
            return TtsVoiceTestResult.Cancelado;
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return TtsVoiceTestResult.Error;
        }
        finally
        {
            lock (activeLock)
            {
                if (ReferenceEquals(active, linked))
                    active = null;
            }
            linked?.Dispose();
            Interlocked.Exchange(ref running, 0);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        Cancel();
    }
}
