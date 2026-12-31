using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TwitchTtsApp.Actualizaciones;

public enum EstadoActualizacion
{
    SinNovedad,
    Disponible,
    Cancelado,
    Fallo
}

public enum MotivoFalloActualizacion
{
    Ninguno,
    Red,
    Timeout,
    Http403,
    Http404,
    Http429,
    HttpOtro,
    RespuestaInvalida,
    VersionInvalida,
    UrlRechazada,
    Error
}

public sealed class ResultadoActualizacion
{
    private ResultadoActualizacion(
        EstadoActualizacion estado,
        MotivoFalloActualizacion motivo,
        string? version,
        string? url)
    {
        Estado = estado;
        Motivo = motivo;
        Version = version;
        Url = url;
    }

    public EstadoActualizacion Estado { get; }
    public MotivoFalloActualizacion Motivo { get; }
    public string? Version { get; }
    public string? Url { get; }

    internal static ResultadoActualizacion SinNovedad() =>
        new(EstadoActualizacion.SinNovedad, MotivoFalloActualizacion.Ninguno, null, null);

    internal static ResultadoActualizacion Disponible(string version, string url) =>
        new(EstadoActualizacion.Disponible, MotivoFalloActualizacion.Ninguno, version, url);

    internal static ResultadoActualizacion Cancelado() =>
        new(EstadoActualizacion.Cancelado, MotivoFalloActualizacion.Ninguno, null, null);

    internal static ResultadoActualizacion Fallo(MotivoFalloActualizacion motivo) =>
        new(EstadoActualizacion.Fallo, motivo, null, null);
}

public sealed class ComprobadorActualizaciones
{
    private const string UrlUltimaRelease =
        "https://api.github.com/repos/Zorginta/CotorrIA/releases/latest";
    private const int LimiteCuerpoBytes = 256 * 1024;
    private static readonly TimeSpan TimeoutPorDefecto = TimeSpan.FromSeconds(5);
    private static readonly HttpClient ClienteCompartido = CrearClienteCompartido();

    private readonly HttpClient cliente;
    private readonly TimeSpan timeout;
    private readonly string versionActual;

    public ComprobadorActualizaciones()
        : this(ClienteCompartido, TimeoutPorDefecto, AppVersion.Current)
    {
    }

    internal ComprobadorActualizaciones(
        HttpClient cliente,
        TimeSpan timeout,
        string versionActual)
    {
        this.cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        if (timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeout));
        this.timeout = timeout;
        this.versionActual = versionActual ?? string.Empty;
    }

    public async Task<ResultadoActualizacion> ComprobarAsync(
        CancellationToken cancellationToken)
    {
        using var timeoutCts =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, UrlUltimaRelease);
            solicitud.Headers.TryAddWithoutValidation(
                "User-Agent",
                $"CotorrIA/{versionActual}");
            solicitud.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var respuesta = await cliente.SendAsync(
                solicitud,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token).ConfigureAwait(false);

            if (respuesta.StatusCode != HttpStatusCode.OK)
                return ResultadoActualizacion.Fallo(MapearEstadoHttp(respuesta.StatusCode));

            var cuerpo = await LeerCuerpoLimitadoAsync(
                respuesta.Content,
                timeoutCts.Token).ConfigureAwait(false);
            if (cuerpo is null)
                return ResultadoActualizacion.Fallo(
                    MotivoFalloActualizacion.RespuestaInvalida);

            return ProcesarRespuesta(cuerpo);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ResultadoActualizacion.Cancelado();
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.Timeout);
        }
        catch (HttpRequestException)
        {
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.Red);
        }
        catch (IOException)
        {
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.Red);
        }
        catch (JsonException)
        {
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.RespuestaInvalida);
        }
        catch (Exception)
        {
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.Error);
        }
    }

    private ResultadoActualizacion ProcesarRespuesta(byte[] cuerpo)
    {
        using var documento = JsonDocument.Parse(cuerpo);
        var raiz = documento.RootElement;

        if (raiz.ValueKind != JsonValueKind.Object)
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.RespuestaInvalida);

        if (!raiz.TryGetProperty("tag_name", out var tagElemento) ||
            tagElemento.ValueKind != JsonValueKind.String ||
            !raiz.TryGetProperty("html_url", out var urlElemento) ||
            urlElemento.ValueKind != JsonValueKind.String)
        {
            return ResultadoActualizacion.Fallo(
                MotivoFalloActualizacion.RespuestaInvalida);
        }

        if (!TryLeerBooleano(raiz, "draft", out var borrador) ||
            !TryLeerBooleano(raiz, "prerelease", out var preliminar))
        {
            return ResultadoActualizacion.Fallo(
                MotivoFalloActualizacion.RespuestaInvalida);
        }

        if (borrador || preliminar)
            return ResultadoActualizacion.SinNovedad();

        if (!VersionPublicada.TryParse(versionActual, out var actual) ||
            !VersionPublicada.TryParse(tagElemento.GetString(), out var remota))
        {
            return ResultadoActualizacion.Fallo(
                MotivoFalloActualizacion.VersionInvalida);
        }

        if (!VersionPublicada.EsMasNueva(actual, remota))
            return ResultadoActualizacion.SinNovedad();

        var url = urlElemento.GetString();
        if (url is null || !VersionPublicada.EsUrlPermitida(url))
            return ResultadoActualizacion.Fallo(MotivoFalloActualizacion.UrlRechazada);

        return ResultadoActualizacion.Disponible(remota.ToString(3), url);
    }

    private static bool TryLeerBooleano(
        JsonElement raiz,
        string nombre,
        out bool valor)
    {
        valor = false;
        if (!raiz.TryGetProperty(nombre, out var elemento))
            return true;
        if (elemento.ValueKind == JsonValueKind.True)
        {
            valor = true;
            return true;
        }
        if (elemento.ValueKind == JsonValueKind.False)
            return true;

        return false;
    }

    private static MotivoFalloActualizacion MapearEstadoHttp(HttpStatusCode estado) =>
        estado switch
        {
            HttpStatusCode.Forbidden => MotivoFalloActualizacion.Http403,
            HttpStatusCode.NotFound => MotivoFalloActualizacion.Http404,
            HttpStatusCode.TooManyRequests => MotivoFalloActualizacion.Http429,
            _ => MotivoFalloActualizacion.HttpOtro
        };

    private static async Task<byte[]?> LeerCuerpoLimitadoAsync(
        HttpContent contenido,
        CancellationToken cancellationToken)
    {
        if (contenido.Headers.ContentLength is long longitud &&
            longitud > LimiteCuerpoBytes)
        {
            return null;
        }

        using var flujo = await contenido.ReadAsStreamAsync(
            cancellationToken).ConfigureAwait(false);
        using var memoria = new MemoryStream();
        var buffer = new byte[8192];

        while (true)
        {
            var leidos = await flujo.ReadAsync(
                buffer.AsMemory(0, buffer.Length),
                cancellationToken).ConfigureAwait(false);
            if (leidos == 0)
                break;
            if (memoria.Length + leidos > LimiteCuerpoBytes)
                return null;
            memoria.Write(buffer, 0, leidos);
        }

        return memoria.ToArray();
    }

    private static HttpClient CrearClienteCompartido()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        };
        return new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }
}
