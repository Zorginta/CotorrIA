namespace TwitchTtsApp;

public sealed class CanjesTwitchSinOperacion : ICanjesTwitchCompartidos
{
    public static CanjesTwitchSinOperacion Instancia { get; } = new();

    public Task ReconnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync() => Task.CompletedTask;
}
