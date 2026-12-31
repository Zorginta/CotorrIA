using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public static class AiServiceFactory
{
    public static AiService Create(AppConfig config, AppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        var secret = SecretProtector.Load();

        var primary = CreateClient(
            config.AiPrimaryBaseUrl,
            config.AiPrimaryModel,
            secret.AiPrimaryApiKey,
            config.AiPrimaryReasoningEffort,
            config.AiTemperature,
            config.AiMaxTokens,
            logger);
        var fallback = CreateClient(
            config.AiFallbackBaseUrl,
            config.AiFallbackModel,
            secret.AiFallbackApiKey,
            config.AiFallbackReasoningEffort,
            config.AiTemperature,
            config.AiMaxTokens,
            logger);

        var usagePath = Path.Combine(AppConfig.ConfigDirectory, "ai-usage.json");
        var limiter = new AiRateLimiter(
            config.AiMaxPerMinute,
            config.AiMaxPerDay,
            usagePath);

        return new AiService(
            primary,
            fallback,
            limiter,
            config.AiErrorPhrase ?? "",
            logger: logger);
    }

    private static IAiClient? CreateClient(
        string? baseUrl,
        string? model,
        string? apiKey,
        string? reasoningEffort,
        double temperature,
        int maxTokens,
        AppLogger? logger)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) ||
            string.IsNullOrWhiteSpace(model) ||
            string.IsNullOrWhiteSpace(apiKey))
            return null;

        return new OpenAiCompatibleClient(
            baseUrl.Trim(),
            apiKey.Trim(),
            model.Trim(),
            maxTokens: maxTokens,
            temperature: temperature,
            reasoningEffort: string.IsNullOrWhiteSpace(reasoningEffort)
                ? null
                : reasoningEffort.Trim(),
            logger: logger);
    }
}
