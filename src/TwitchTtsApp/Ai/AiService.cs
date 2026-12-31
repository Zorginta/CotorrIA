using System.Diagnostics;
using System.Globalization;
using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public enum AiReplyKind
{
    Text,
    FixedPhrase,
    Silence
}

public sealed class AiReply
{
    private AiReply(AiReplyKind kind, string text, string? providerKey, bool rateLimited = false)
    {
        Kind = kind;
        Text = text;
        ProviderKey = providerKey;
        RateLimited = rateLimited;
    }

    public AiReplyKind Kind { get; }
    public string Text { get; }
    public string? ProviderKey { get; }
    public bool RateLimited { get; }

    public static AiReply FromText(string text, string providerKey) =>
        new(AiReplyKind.Text, text ?? "", providerKey);

    public static AiReply FromFixedPhrase(string text) =>
        new(AiReplyKind.FixedPhrase, text ?? "", null);

    public static AiReply Silence(bool rateLimited = false) =>
        new(AiReplyKind.Silence, "", null, rateLimited);
}

public sealed class AiService
{
    private static readonly TimeSpan FixedPhraseCooldown = TimeSpan.FromSeconds(60);

    private const string ErrorEvent = "IA_FALLO";

    private readonly IAiClient? primary;
    private readonly IAiClient? fallback;
    private readonly AiRateLimiter limiter;
    private readonly string fixedPhrase;
    private readonly Func<DateTime> utcNow;
    private readonly AppLogger? logger;
    private readonly object phraseSync = new();
    private DateTime? lastFixedPhraseAt;

    public AiService(
        IAiClient? primary,
        IAiClient? fallback,
        AiRateLimiter limiter,
        string fixedPhrase,
        Func<DateTime>? utcNow = null,
        AppLogger? logger = null)
    {
        this.primary = primary;
        this.fallback = fallback;
        this.limiter = limiter;
        this.fixedPhrase = fixedPhrase ?? "";
        this.utcNow = utcNow ?? (() => DateTime.UtcNow);
        this.logger = logger;
    }

    public async Task<AiReply> AskAsync(
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (primary is null && fallback is null)
            return AiReply.Silence();

        if (!TryAcquireSafe("total"))
            return AiReply.Silence(rateLimited: true);

        var attempted = false;

        if (primary is not null)
        {
            attempted = true;
            var sw = Stopwatch.StartNew();
            var result = await CallAsync(primary, messages, cancellationToken, logger);
            LogAttempt("IA_PRIMARIO_MS", "primary", result, sw.ElapsedMilliseconds);
            if (result is not null && result.Success)
                return AiReply.FromText(result.Text, "primary");
        }

        if (fallback is not null)
        {
            attempted = true;
            var sw = Stopwatch.StartNew();
            var result = await CallAsync(fallback, messages, cancellationToken, logger);
            LogAttempt("IA_RESPALDO_MS", "fallback", result, sw.ElapsedMilliseconds);
            if (result is not null && result.Success)
                return AiReply.FromText(result.Text, "fallback");
        }

        if (!attempted || string.IsNullOrWhiteSpace(fixedPhrase))
            return AiReply.Silence();

        lock (phraseSync)
        {
            var now = utcNow();
            if (lastFixedPhraseAt.HasValue &&
                now - lastFixedPhraseAt.Value < FixedPhraseCooldown)
                return AiReply.Silence();

            lastFixedPhraseAt = now;
        }

        return AiReply.FromFixedPhrase(fixedPhrase);
    }

    private bool TryAcquireSafe(string providerKey)
    {
        try
        {
            return limiter is not null && limiter.TryAcquire(providerKey);
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return false;
        }
    }

    private void LogAttempt(
        string evento,
        string provider,
        AiResult? result,
        long elapsedMs)
    {
        var http = result?.HttpStatus?.ToString(CultureInfo.InvariantCulture) ?? "0";
        var ok = result is not null && result.Success ? 1 : 0;
        var error = result?.Error ?? AiError.Other;
        logger?.Log(
            evento,
            $"ms={elapsedMs.ToString(CultureInfo.InvariantCulture)} prov={provider} http={http} ok={ok} err={error}");
    }

    private static async Task<AiResult?> CallAsync(
        IAiClient client,
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken,
        AppLogger? logger = null)
    {
        try
        {
            return await client.CompleteAsync(messages, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogException(ErrorEvent, ex);
            return null;
        }
    }
}
