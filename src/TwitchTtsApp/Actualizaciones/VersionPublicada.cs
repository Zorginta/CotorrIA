using System.Globalization;

namespace TwitchTtsApp.Actualizaciones;

public static class VersionPublicada
{
    private const string PrefijoUrlRelease =
        "https://github.com/Zorginta/CotorrIA/";
    private const string PrefijoHostUrl =
        "https://github.com";
    private const string PrefijoRutaRelease =
        "/Zorginta/CotorrIA/";

    public static bool TryParse(string? texto, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        var valor = texto.Trim();
        if (valor.Length > 0 && (valor[0] == 'v' || valor[0] == 'V'))
            valor = valor[1..];

        var partes = valor.Split('.', StringSplitOptions.None);
        if (partes.Length != 3)
            return false;

        if (!TryParseComponente(partes[0], out var mayor) ||
            !TryParseComponente(partes[1], out var menor) ||
            !TryParseComponente(partes[2], out var build))
        {
            return false;
        }

        version = new Version(mayor, menor, build);
        return true;
    }

    public static bool EsMasNueva(Version actual, Version remota) =>
        remota.CompareTo(actual) > 0;

    public static bool EsUrlPermitida(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return false;
        if (!url.StartsWith(PrefijoUrlRelease, StringComparison.Ordinal))
            return false;

        foreach (var caracter in url)
        {
            if (char.IsControl(caracter) || caracter == '\\')
                return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!uri.IsDefaultPort || uri.Port != 443)
            return false;
        if (!string.IsNullOrEmpty(uri.UserInfo))
            return false;

        var inicioRuta = PrefijoHostUrl.Length;
        var finRuta = url.IndexOfAny(['?', '#'], inicioRuta);
        var rutaCruda = finRuta >= 0
            ? url[inicioRuta..finRuta]
            : url[inicioRuta..];
        if (!RutaPermitida(rutaCruda) || !RutaPermitida(uri.AbsolutePath))
            return false;

        string rutaCrudaDecodificada;
        try
        {
            rutaCrudaDecodificada = Uri.UnescapeDataString(rutaCruda);
        }
        catch (UriFormatException)
        {
            return false;
        }

        return RutaPermitida(rutaCrudaDecodificada);
    }

    private static bool RutaPermitida(string ruta)
    {
        if (!ruta.StartsWith(PrefijoRutaRelease, StringComparison.Ordinal))
            return false;

        foreach (var caracter in ruta)
        {
            if (char.IsControl(caracter) || caracter == '\\')
                return false;
        }

        var segmentos = ruta.Split('/', StringSplitOptions.None);
        foreach (var segmento in segmentos)
        {
            if (segmento == "." || segmento == "..")
                return false;
        }

        return true;
    }

    private static bool TryParseComponente(string texto, out int valor) =>
        int.TryParse(
            texto,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out valor);
}
