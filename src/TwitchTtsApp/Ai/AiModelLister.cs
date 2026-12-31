using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TwitchTtsApp.Ai;

public sealed class AiModelListResult
{
    private AiModelListResult(bool success, IReadOnlyList<string> models, AiError error, int? httpStatus)
    {
        Success = success;
        Models = models;
        Error = error;
        HttpStatus = httpStatus;
    }

    public bool Success { get; }
    public IReadOnlyList<string> Models { get; }
    public AiError Error { get; }
    public int? HttpStatus { get; }

    public static AiModelListResult Ok(IReadOnlyList<string> models) =>
        new(true, models, AiError.None, null);

    public static AiModelListResult Fail(AiError error, int? httpStatus = null) =>
        new(false, Array.Empty<string>(), error, httpStatus);
}

public static class AiModelLister
{
    private static readonly HttpClient Http = new()
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public static async Task<AiModelListResult> ListAsync(
        string baseUrl,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{baseUrl.TrimEnd('/')}/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var response = await Http.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                timeoutCts.Token);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return AiModelListResult.Fail(AiError.RateLimited, (int)response.StatusCode);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return AiModelListResult.Fail(AiError.Auth, (int)response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return AiModelListResult.Fail(AiError.Other, (int)response.StatusCode);

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Array)
                return AiModelListResult.Fail(AiError.Other, (int)response.StatusCode);

            var ids = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("id", out var idElement) ||
                    idElement.ValueKind != JsonValueKind.String)
                    continue;

                var id = idElement.GetString();
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                id = id.Trim();
                if (id.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                    id = id["models/".Length..];
                if (id.Length > 0)
                    ids.Add(id);
            }

            return AiModelListResult.Ok(ids.ToList());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            return AiModelListResult.Fail(AiError.Timeout);
        }
        catch (HttpRequestException)
        {
            return AiModelListResult.Fail(AiError.Network);
        }
        catch (Exception)
        {
            return AiModelListResult.Fail(AiError.Other);
        }
    }
}
