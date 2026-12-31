namespace TwitchTtsApp.Ai;

public static class AiModelFilter
{
    private static readonly string[] ExcludedWords =
    {
        "embedding", "imagen", "imagen-", "veo", "tts", "aqa", "image",
        "audio", "live", "robotics", "computer-use", "lyria"
    };

    private static readonly string[] OpenRouterFreeSuffixes =
    {
        ":free"
    };

    private static readonly string[] LikelyFreeWords =
    {
        "flash", "gemma", "hydrogen"
    };

    private static readonly string[] LikelyPaidWords =
    {
        "pro", "carbon", "neon", "argon"
    };

    private const string OpenRouterHost = "openrouter.ai";

    public static List<string> FilterModels(
        IEnumerable<string> ids,
        string baseUrl,
        bool onlyLikelyFree)
    {
        var isOpenRouter = (baseUrl ?? "").Contains(
            OpenRouterHost, StringComparison.OrdinalIgnoreCase);

        var result = new List<string>();
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
                continue;

            if (ExcludedWords.Any(word =>
                id.Contains(word, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (onlyLikelyFree)
            {
                if (isOpenRouter)
                {
                    if (!OpenRouterFreeSuffixes.Any(suffix =>
                        id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
                        continue;
                }
                else
                {
                    if (!LikelyFreeWords.Any(word =>
                        id.Contains(word, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (LikelyPaidWords.Any(word =>
                        id.Contains(word, StringComparison.OrdinalIgnoreCase)))
                        continue;
                }
            }

            result.Add(id);
        }

        return result;
    }
}
