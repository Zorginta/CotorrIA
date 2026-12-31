using System.Diagnostics;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public enum SttTestOutcomeKind
{
    Exito,
    Error,
    Cancelado,
    Ocupado
}

public sealed record SttTestOutcome(
    SttTestOutcomeKind Kind,
    string Text,
    string Message,
    double ElapsedSeconds);

public sealed class SttTestRunner : IDisposable
{
    private const string ErrorEvent = "VOZ_STT_PROBAR";

    private readonly AppLogger? logger;
    private readonly string tempDirectory;
    private readonly Func<string, string, string, string, ITranscriber> crearTranscriber;
    private readonly object activeLock = new();
    private CancellationTokenSource? active;
    private int running;
    private int disposed;

    public SttTestRunner(
        AppLogger? logger = null,
        Func<string, string, string, string, ITranscriber>? crearTranscriber = null,
        string? tempDirectory = null)
    {
        this.logger = logger;
        this.tempDirectory = string.IsNullOrWhiteSpace(tempDirectory)
            ? PushToTalkRecorder.TempDirectory
            : tempDirectory;
        this.crearTranscriber = crearTranscriber ?? ((baseUrl, apiKey, model, language) =>
            new GroqTranscriber(baseUrl, apiKey, model, language, logger: logger));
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

    public async Task<SttTestOutcome> RunAsync(
        string baseUrl,
        string apiKey,
        string model,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref disposed) != 0)
            return new SttTestOutcome(SttTestOutcomeKind.Cancelado, "", "", 0);
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            return new SttTestOutcome(SttTestOutcomeKind.Ocupado, "", "", 0);

        CancellationTokenSource? linked = null;
        string? tempPath = null;
        try
        {
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (activeLock)
            {
                if (Volatile.Read(ref disposed) != 0)
                    return new SttTestOutcome(SttTestOutcomeKind.Cancelado, "", "", 0);
                active = linked;
            }

            linked.Token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(tempDirectory);
            var ruta = Path.Combine(
                tempDirectory, $"stt_test_{Guid.NewGuid():N}.wav");
            tempPath = ruta;
            GroqTranscriber.CreateSilentWav(ruta, 1.0);

            var transcriber = crearTranscriber(baseUrl, apiKey, model, language);
            var stopwatch = Stopwatch.StartNew();
            var result = await Task.Run(
                    () => transcriber.TranscribeAsync(ruta, linked.Token),
                    CancellationToken.None)
                .ConfigureAwait(false);
            stopwatch.Stop();
            linked.Token.ThrowIfCancellationRequested();
            var elapsed = stopwatch.Elapsed.TotalSeconds;

            if (result.Success)
            {
                return new SttTestOutcome(
                    SttTestOutcomeKind.Exito, result.Text, "", elapsed);
            }
            if (result.HttpStatus == 200)
            {
                return new SttTestOutcome(
                    SttTestOutcomeKind.Exito, "", "", elapsed);
            }
            return new SttTestOutcome(
                SttTestOutcomeKind.Error, "", result.Message, elapsed);
        }
        catch (OperationCanceledException) when (
            linked?.IsCancellationRequested == true ||
            cancellationToken.IsCancellationRequested)
        {
            return new SttTestOutcome(SttTestOutcomeKind.Cancelado, "", "", 0);
        }
        catch (Exception ex)
        {
            logger?.Log(ErrorEvent, ex.GetType().Name);
            return new SttTestOutcome(
                SttTestOutcomeKind.Error, "", "no se pudo probar la clave.", 0);
        }
        finally
        {
            if (tempPath is not null)
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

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
