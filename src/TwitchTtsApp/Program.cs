namespace TwitchTtsApp;

internal sealed class Program
{
    private static async Task<int> Main()
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        AppConfig config;
        try
        {
            config = AppConfig.Load();
        }
        catch (MigracionDatosIncompletaException)
        {
            Console.Error.WriteLine(AppConfig.MigrationFailedMessage);
            return 1;
        }
        var secret = SecretProtector.Load();
        var engine = new TtsEngine(config, secret);
        var oauth = new TwitchOAuthService(config, secret);
        var queue = new TtsQueue(config, engine);

        async Task HandleMessage(string user, string message) =>
            await HandleChatMessageAsync(config, queue, user, message, cancellation.Token);

        var twitch = new TwitchChatSource(config, secret, oauth, HandleMessage);
        var server = new LocalServer(config, queue);
        await server.StartAsync(cancellation.Token);
        await twitch.ReconnectAsync(cancellation.Token);

        Console.WriteLine($"CotorrIA iniciado en http://127.0.0.1:{config.Port}");
        try
        {
            await Task.Delay(Timeout.Infinite, cancellation.Token);
        }
        catch (OperationCanceledException) { }

        twitch.Stop();
        await server.StopAsync();
        return 0;
    }

    private static Task HandleChatMessageAsync(
        AppConfig config, TtsQueue queue, string user, string message,
        CancellationToken cancellationToken)
    {
        // El TTS por chat se retiro; este harness ya no encola texto del chat.
        return Task.CompletedTask;
    }
}
