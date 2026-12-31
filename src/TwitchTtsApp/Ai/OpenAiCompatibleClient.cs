using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public sealed class OpenAiCompatibleClient : IAiClient
{
    private const string ErrorEvent = "IA_FALLO";

    private static readonly HttpClient Http = new()
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string baseUrl;
    private readonly string apiKey;
    private readonly string model;
    private readonly int maxTokens;
    private readonly double temperature;
    private readonly int timeoutSeconds;
    private readonly string? reasoningEffort;
    private readonly AppLogger? logger;

    public OpenAiCompatibleClient(
        string baseUrl,
        string apiKey,
        string model,
        int maxTokens = 150,
        double temperature = 0.9,
        int timeoutSeconds = 15,
        string? reasoningEffort = null,
        AppLogger? logger = null)
    {
        this.baseUrl = baseUrl;
        this.apiKey = apiKey;
        this.model = model;
        this.maxTokens = Math.Clamp(maxTokens, 20, 1000);
        this.temperature = double.IsNaN(temperature)
            ? 0.9
            : Math.Clamp(temperature, 0.0, 2.0);
        this.timeoutSeconds = timeoutSeconds;
        this.reasoningEffort = reasoningEffort;
        this.logger = logger;
    }

    private static bool EndsWithSentenceTerminator(string text)
    {
        var index = text.Length - 1;
        while (index >= 0 &&
               text[index] is '"' or '\'' or '”' or '’' or '»' or ')' or ']')
            index--;
        return index >= 0 && text[index] is '.' or '!' or '?' or '…';
    }

    public async Task<AiResult> CompleteAsync(
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            var payload = new JsonObject
            {
                ["model"] = model,
                ["messages"] = JsonSerializer.SerializeToNode(messages, JsonOptions),
                ["max_tokens"] = maxTokens,
                ["temperature"] = temperature
            };
            if (!string.IsNullOrWhiteSpace(reasoningEffort))
                payload["reasoning_effort"] = reasoningEffort.Trim();

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl.TrimEnd('/')}/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = new StringContent(
                payload.ToJsonString(),
                Encoding.UTF8,
                "application/json");

            using var response = await Http.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
                logger?.Log(
                    ErrorEvent,
                    codigo: "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return AiResult.Fail(AiError.RateLimited, (int)response.StatusCode);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return AiResult.Fail(AiError.Auth, (int)response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return AiResult.Fail(AiError.Other, (int)response.StatusCode);

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
                return AiResult.Fail(AiError.Other, (int)response.StatusCode);

            var firstChoice = choices[0];
            if (firstChoice.ValueKind != JsonValueKind.Object)
                return AiResult.Fail(AiError.Other, (int)response.StatusCode);

            var finishReason = firstChoice.TryGetProperty("finish_reason", out var finishElement) &&
                               finishElement.ValueKind == JsonValueKind.String
                ? finishElement.GetString()
                : null;
            if (string.Equals(finishReason, "content_filter", StringComparison.OrdinalIgnoreCase))
                return AiResult.Fail(AiError.EmptyResponse, (int)response.StatusCode);

            if (!firstChoice.TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object ||
                !message.TryGetProperty("content", out var contentElement))
                return AiResult.Fail(AiError.Other, (int)response.StatusCode);

            if (contentElement.ValueKind == JsonValueKind.Null)
                return AiResult.Fail(AiError.EmptyResponse, (int)response.StatusCode);
            if (contentElement.ValueKind != JsonValueKind.String)
                return AiResult.Fail(AiError.Other, (int)response.StatusCode);

            var content = contentElement.GetString();
            if (string.IsNullOrWhiteSpace(content))
                return AiResult.Fail(AiError.EmptyResponse, (int)response.StatusCode);

            var cleaned = AiTextCleaner.Clean(content);
            var truncatedByLength = string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase);
            if (truncatedByLength)
                cleaned = AiTextCleaner.TrimToLastSentence(cleaned);
            if (cleaned.Length == 0 ||
                (truncatedByLength && !EndsWithSentenceTerminator(cleaned)))
                return AiResult.Fail(AiError.EmptyResponse, (int)response.StatusCode);

            return AiResult.Ok(cleaned, (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested)
        {
            logger?.LogException(ErrorEvent, ex);
            return AiResult.Fail(AiError.Timeout);
        }
        catch (HttpRequestException ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return AiResult.Fail(AiError.Network);
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return AiResult.Fail(AiError.Other);
        }
    }
}
