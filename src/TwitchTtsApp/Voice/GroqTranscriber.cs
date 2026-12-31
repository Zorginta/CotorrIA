using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Voice;

public enum SttError
{
    None,
    Timeout,
    RateLimited,
    Auth,
    Network,
    EmptyResponse,
    Other
}

public sealed class SttResult
{
    private SttResult(
        bool success,
        string text,
        SttError error,
        string message,
        int? httpStatus = null)
    {
        Success = success;
        Text = text;
        Error = error;
        Message = message;
        HttpStatus = httpStatus;
    }

    public bool Success { get; }
    public string Text { get; }
    public SttError Error { get; }
    public string Message { get; }
    public int? HttpStatus { get; }

    public static SttResult Ok(string text, int? httpStatus = null) =>
        new(true, text ?? "", SttError.None, "", httpStatus);

    public static SttResult Fail(SttError error, string message, int? httpStatus = null) =>
        new(false, "", error, message, httpStatus);
}

public interface ITranscriber
{
    Task<SttResult> TranscribeAsync(
        string wavPath,
        CancellationToken cancellationToken = default);
}

public sealed class GroqTranscriber : ITranscriber
{
    private const string ErrorEvent = "STT_FALLO";

    private static readonly HttpClient SharedHttp = new()
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    private readonly HttpClient http;
    private readonly string baseUrl;
    private readonly string apiKey;
    private readonly string model;
    private readonly string language;
    private readonly string prompt;
    private readonly int timeoutSeconds;
    private readonly AppLogger? logger;

    public GroqTranscriber(
        string baseUrl,
        string apiKey,
        string model = AppConfig.DefaultAiSttModel,
        string language = AppConfig.DefaultAiSttLanguage,
        string prompt = "",
        int timeoutSeconds = 15,
        HttpClient? httpClient = null,
        AppLogger? logger = null)
    {
        this.baseUrl = string.IsNullOrWhiteSpace(baseUrl)
            ? AppConfig.DefaultAiSttBaseUrl
            : baseUrl.Trim();
        this.apiKey = apiKey ?? "";
        this.model = string.IsNullOrWhiteSpace(model)
            ? AppConfig.DefaultAiSttModel
            : model.Trim();
        this.language = string.IsNullOrWhiteSpace(language)
            ? AppConfig.DefaultAiSttLanguage
            : language.Trim();
        this.prompt = AppConfig.NormalizeAiSttPrompt(prompt);
        this.timeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : 15;
        http = httpClient ?? SharedHttp;
        this.logger = logger;
    }

    public async Task<SttResult> TranscribeAsync(
        string wavPath,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();

        SttResult Finish(SttResult result)
        {
            var http = result.HttpStatus?.ToString(CultureInfo.InvariantCulture) ?? "0";
            logger?.Log(
                "STT_MS",
                $"ms={sw.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} http={http} ok={(result.Success ? 1 : 0)} err={result.Error}");
            return result;
        }

        if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
            return Finish(SttResult.Fail(SttError.Other, "No se encontró el archivo de audio."));

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            var audioBytes = await File.ReadAllBytesAsync(wavPath, timeoutCts.Token);
            using var form = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent(audioBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(fileContent, "file", Path.GetFileName(wavPath));
            form.Add(new StringContent(model, Encoding.UTF8), "model");
            form.Add(new StringContent(language, Encoding.UTF8), "language");
            if (prompt.Length > 0)
                form.Add(new StringContent(prompt, Encoding.UTF8), "prompt");
            form.Add(new StringContent("json", Encoding.UTF8), "response_format");
            form.Add(new StringContent("0", Encoding.UTF8), "temperature");

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl.TrimEnd('/')}/audio/transcriptions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = form;

            using var response = await http.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
                logger?.Log(
                    ErrorEvent,
                    codigo: "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return Finish(SttResult.Fail(
                    SttError.RateLimited,
                    "Groq limitó las consultas (HTTP 429). Esperá un momento.",
                    (int)response.StatusCode));
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Finish(SttResult.Fail(
                    SttError.Auth,
                    $"Clave de Groq inválida o sin permisos (HTTP {(int)response.StatusCode}).",
                    (int)response.StatusCode));
            }
            if (!response.IsSuccessStatusCode)
            {
                return Finish(SttResult.Fail(
                    SttError.Other,
                    $"Groq respondió error HTTP {(int)response.StatusCode}.",
                    (int)response.StatusCode));
            }

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("text", out var textElement) ||
                textElement.ValueKind != JsonValueKind.String)
            {
                return Finish(SttResult.Fail(SttError.Other, "No se pudo transcribir el audio.",
                    (int)response.StatusCode));
            }

            var text = (textElement.GetString() ?? "").Trim();
            if (text.Length == 0)
                return Finish(SttResult.Fail(SttError.EmptyResponse, "No se reconoció voz en el audio.",
                    (int)response.StatusCode));

            return Finish(SttResult.Ok(text, (int)response.StatusCode));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested)
        {
            logger?.LogException(ErrorEvent, ex);
            return Finish(SttResult.Fail(SttError.Timeout,
                $"Groq no respondió a tiempo ({timeoutSeconds} s)."));
        }
        catch (HttpRequestException ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return Finish(SttResult.Fail(SttError.Network, "No se pudo conectar con Groq."));
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return Finish(SttResult.Fail(SttError.Other, "No se pudo transcribir el audio."));
        }
    }

    public static void CreateSilentWav(string path, double seconds = 1.0)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        var format = new WaveFormat(PushToTalkRecorder.SampleRate,
            PushToTalkRecorder.BitsPerSample,
            PushToTalkRecorder.Channels);
        using var writer = new WaveFileWriter(path, format);
        var silence = new byte[(int)Math.Max(1, format.AverageBytesPerSecond * seconds)];
        writer.Write(silence, 0, silence.Length);
    }
}
