namespace TwitchTtsApp.Ai;

public static class AiTriggerValidator
{
    public const string Default = "!ia";

    public static string Normalize(string? value)
    {
        var trigger = (value ?? "").Trim().ToLowerInvariant();
        if (trigger.Length < 2 || trigger.Length > 20 || trigger[0] != '!')
            return Default;
        if (trigger == "!olvidame")
            return Default;

        for (var index = 1; index < trigger.Length; index++)
        {
            var c = trigger[index];
            if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                return Default;
        }

        return trigger;
    }
}
