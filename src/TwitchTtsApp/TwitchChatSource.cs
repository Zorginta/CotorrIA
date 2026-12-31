using TwitchLib.Client;
using TwitchLib.Client.Models;

namespace TwitchTtsApp;

public enum EstadoChatTwitch
{
    Desconocido,
    SinCanal,
    SinSesion,
    Conectando,
    Conectado,
    Desconectado,
    Error
}

public readonly record struct CambioEstadoChatTwitch(
    EstadoChatTwitch Estado,
    string Canal);

public interface IChatTwitchCompartido
{
    event Action<CambioEstadoChatTwitch>? EstadoCambiado;
    Task ReconnectAsync(CancellationToken cancellationToken);
    void Stop();
}

public sealed class TwitchChatSource : IChatTwitchCompartido
{
    private readonly AppConfig config;
    private readonly AppConfig.AwsSecret secret;
    private readonly TwitchOAuthService oauth;
    private readonly Func<string, string, Task> messageHandler;
    private readonly SemaphoreSlim reconnectLock = new(1, 1);
    private TwitchClient? client;

    public event Action<string>? StatusChanged;
    public event Action<CambioEstadoChatTwitch>? EstadoCambiado;
    public string LastSendError { get; private set; } = "";

    public TwitchChatSource(
        AppConfig config,
        AppConfig.AwsSecret secret,
        TwitchOAuthService oauth,
        Func<string, string, Task> messageHandler)
    {
        this.config = config;
        this.secret = secret;
        this.oauth = oauth;
        this.messageHandler = messageHandler;
    }

    public async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        await reconnectLock.WaitAsync(cancellationToken);
        try
        {
            var anterior = Interlocked.Exchange(ref client, null);
            anterior?.Disconnect();

            var canal = NormalizarCanal(config.TwitchChannel);

            if (string.IsNullOrWhiteSpace(config.TwitchChannel))
            {
                NotificarEstado(EstadoChatTwitch.SinCanal, canal);
                NotificarStatus("Twitch: configurá el canal");
                return;
            }

            bool hasValidToken;
            try
            {
                hasValidToken = await oauth.EnsureValidTokenAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                NotificarEstado(EstadoChatTwitch.Error, canal);
                NotificarStatus($"Twitch: no se pudo validar la sesión ({ex.Message})");
                return;
            }

            if (!hasValidToken)
            {
                NotificarEstado(EstadoChatTwitch.SinSesion, canal);
                NotificarStatus("Twitch: conectá tu cuenta");
                return;
            }

            var nuevoCliente = new TwitchClient();
            client = nuevoCliente;
            nuevoCliente.OnConnected += (_, _) =>
            {
                if (!EsClienteActual(nuevoCliente))
                    return;
                NotificarEstado(EstadoChatTwitch.Conectado, canal);
                NotificarStatus($"Twitch: conectado a #{config.TwitchChannel}");
            };
            nuevoCliente.OnDisconnected += (_, _) =>
            {
                if (!EsClienteActual(nuevoCliente))
                    return;
                NotificarEstado(EstadoChatTwitch.Desconectado, canal);
                NotificarStatus("Twitch: desconectado");
            };
            nuevoCliente.OnConnectionError += (_, args) =>
            {
                if (!EsClienteActual(nuevoCliente))
                    return;
                NotificarEstado(EstadoChatTwitch.Error, canal);
                NotificarStatus($"Twitch: error de conexión ({args.Error.Message})");
            };
            nuevoCliente.OnMessageReceived += async (_, args) =>
            {
                if (!EsClienteActual(nuevoCliente))
                    return;
                await messageHandler(args.ChatMessage.Username, args.ChatMessage.Message);
            };

            nuevoCliente.Initialize(
                new ConnectionCredentials(
                    secret.TwitchUsername,
                    $"oauth:{secret.TwitchAccessToken}"),
                config.TwitchChannel.TrimStart('#'));
            NotificarEstado(EstadoChatTwitch.Conectando, canal);
            NotificarStatus($"Twitch: conectando a #{config.TwitchChannel}");
            try
            {
                nuevoCliente.Connect();
            }
            catch (Exception)
            {
                Interlocked.CompareExchange(ref client, null, nuevoCliente);
                NotificarEstado(EstadoChatTwitch.Error, canal);
                NotificarStatus("Twitch: error de conexión");
                throw;
            }
        }
        finally
        {
            reconnectLock.Release();
        }
    }

    private bool EsClienteActual(TwitchClient candidato) =>
        ReferenceEquals(Volatile.Read(ref client), candidato);

    private static string NormalizarCanal(string canal) =>
        string.IsNullOrWhiteSpace(canal) ? "" : canal.Trim().TrimStart('#');

    private void NotificarEstado(EstadoChatTwitch estado, string canal)
    {
        var manejadores = EstadoCambiado;
        if (manejadores is null)
            return;

        var cambio = new CambioEstadoChatTwitch(estado, canal);
        foreach (var manejador in manejadores.GetInvocationList())
        {
            try
            {
                ((Action<CambioEstadoChatTwitch>)manejador)(cambio);
            }
            catch
            {
            }
        }
    }

    private void NotificarStatus(string mensaje)
    {
        var manejadores = StatusChanged;
        if (manejadores is null)
            return;

        foreach (var manejador in manejadores.GetInvocationList())
        {
            try
            {
                ((Action<string>)manejador)(mensaje);
            }
            catch
            {
            }
        }
    }

    public bool TrySendMessage(string text)
    {
        LastSendError = "";
        try
        {
            var channelName = config.TwitchChannel.TrimStart('#');
            if (client is null ||
                !client.IsConnected ||
                !client.JoinedChannels.Any(joined => string.Equals(
                    joined.Channel, channelName, StringComparison.OrdinalIgnoreCase)))
            {
                LastSendError = "Twitch no está conectado al chat.";
                return false;
            }

            var cleaned = text
                .Replace("\r\n", " ")
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Trim();
            if (cleaned.Length > 400)
                cleaned = cleaned[..400].Trim();
            if (cleaned.Length == 0)
            {
                LastSendError = "El texto quedó vacío.";
                return false;
            }
            if (cleaned[0] is '!' or '/' or '.')
            {
                LastSendError = "El texto no puede empezar con !, / ni .";
                return false;
            }

            client.SendMessage(channelName, cleaned);
            return true;
        }
        catch (Exception ex)
        {
            LastSendError = ex.Message;
            return false;
        }
    }

    public void Stop()
    {
        var anterior = Interlocked.Exchange(ref client, null);
        try
        {
            anterior?.Disconnect();
        }
        finally
        {
            NotificarEstado(EstadoChatTwitch.Desconectado, NormalizarCanal(config.TwitchChannel));
            NotificarStatus("Twitch: desconectado");
        }
    }
}
