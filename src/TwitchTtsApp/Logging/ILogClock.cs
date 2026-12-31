namespace TwitchTtsApp.Logging;

public interface ILogClock
{
    DateTime Now { get; }
}

internal sealed class SystemLogClock : ILogClock
{
    public static readonly SystemLogClock Instance = new();

    private SystemLogClock()
    {
    }

    public DateTime Now => DateTime.Now;
}
