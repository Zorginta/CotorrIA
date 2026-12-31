using TwitchTtsApp.Logging;

namespace TwitchTtsApp.Ai;

public sealed class AiServiceHolder
{
    private AiService current;

    public AiServiceHolder()
        : this(new AiService(
            null,
            null,
            new AiRateLimiter(0, 0, ""),
            ""))
    {
    }

    public AiServiceHolder(AiService initial)
    {
        current = initial ?? throw new ArgumentNullException(nameof(initial));
    }

    public AiService Current => Volatile.Read(ref current);

    public void Set(AiService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        Volatile.Write(ref current, service);
    }

    public void Rebuild(AppConfig config, AppLogger? logger = null)
    {
        var rebuilt = AiServiceFactory.Create(config, logger);
        Volatile.Write(ref current, rebuilt);
    }
}
