using System.Globalization;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public sealed class SttProcessOptions
{
    public double SilenceThresholdDb { get; set; } = AppConfig.DefaultAiSttSilenceThresholdDb;
    public int MinVoiceMs { get; set; } = AppConfig.DefaultAiSttMinVoiceMs;
    public int MaxAudioSecondsPerDay { get; set; } = AppConfig.DefaultAiSttMaxAudioSecondsPerDay;
    public string ApiKey { get; set; } = "";
}

public sealed class SttProcessResult
{
    private SttProcessResult(bool success, string text, string message, bool limitReached)
    {
        Success = success;
        Text = text;
        Message = message;
        LimitReached = limitReached;
    }

    public bool Success { get; }
    public string Text { get; }
    public string Message { get; }
    public bool LimitReached { get; }

    public static SttProcessResult Ok(string text) => new(true, text, "", false);
    public static SttProcessResult Fail(string message, bool limitReached = false) =>
        new(false, "", message, limitReached);
}

public sealed class SttService
{
    private const string ErrorEvent = "STT_FALLO";

    private readonly SttRateLimiter limiter;
    private readonly AppLogger? logger;

    public SttService(SttRateLimiter limiter, AppLogger? logger = null)
    {
        this.limiter = limiter;
        this.logger = logger;
    }

    public async Task<SttProcessResult> TranscribeAsync(
        string wavPath,
        double audioSeconds,
        ITranscriber transcriber,
        SttProcessOptions options,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(options.ApiKey))
                return SttProcessResult.Fail("Falta la clave de Groq");

            AudioLevelAnalysis? analysis = null;
            try
            {
                analysis = AudioLevelAnalyzer.Analyze(wavPath, options.SilenceThresholdDb);
            }
            catch (Exception ex)
            {
                logger?.LogException(ErrorEvent, ex);
                analysis = null;
            }

            if (analysis is not null && analysis.VoiceMs < options.MinVoiceMs)
            {
                var level = analysis.RmsDbFs.ToString("0.0", CultureInfo.InvariantCulture);
                return SttProcessResult.Fail(
                    $"Voz a texto: silencio, no se envió (nivel {level} dB)");
            }

            var decision = limiter.TryAcquire(audioSeconds, options.MaxAudioSecondsPerDay);
            if (!decision.Allowed)
                return SttProcessResult.Fail(decision.Message, limitReached: true);

            var result = await transcriber.TranscribeAsync(wavPath, cancellationToken);
            return result.Success
                ? SttProcessResult.Ok(result.Text)
                : SttProcessResult.Fail(result.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return SttProcessResult.Fail("No se pudo transcribir el audio.");
        }
        finally
        {
            TryDelete(wavPath);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
