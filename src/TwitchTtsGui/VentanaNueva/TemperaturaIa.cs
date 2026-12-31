using System.Globalization;

namespace TwitchTtsGui.VentanaNueva;

internal static class TemperaturaIa
{
    public const decimal Minimo = 0.0m;
    public const decimal Maximo = 2.0m;

    public static bool TryParse(string? texto, out decimal valor)
    {
        valor = 0m;
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        var normalizado = texto.Trim().Replace(',', '.');
        if (!decimal.TryParse(
                normalizado,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var numero))
            return false;

        valor = Normalizar(numero);
        return true;
    }

    public static decimal Normalizar(decimal valor) =>
        Math.Round(Math.Clamp(valor, Minimo, Maximo), 1, MidpointRounding.AwayFromZero);

    public static string Formatear(decimal valor) =>
        Normalizar(valor).ToString("0.0", CultureInfo.InvariantCulture);
}
