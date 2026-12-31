namespace TwitchTtsApp.Ai;

public interface IAiClient
{
    Task<AiResult> CompleteAsync(
        IReadOnlyList<AiMessage> messages,
        CancellationToken cancellationToken);
}
