using Microsoft.Win32;

namespace TwitchTtsGui;

internal interface IAlmacenInicioConWindows
{
    string? Leer(string nombre);
    void Escribir(string nombre, string valor);
    void Borrar(string nombre);
}

internal sealed class AlmacenRegistroInicioConWindows : IAlmacenInicioConWindows
{
    private const string ClaveRegistro = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string? Leer(string nombre)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ClaveRegistro, writable: false);
        return key?.GetValue(nombre) as string;
    }

    public void Escribir(string nombre, string valor)
    {
        using var key = Registry.CurrentUser.CreateSubKey(ClaveRegistro, writable: true)
            ?? throw new InvalidOperationException("No se pudo abrir la configuración de inicio de Windows.");
        key.SetValue(nombre, valor, RegistryValueKind.String);
    }

    public void Borrar(string nombre)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ClaveRegistro, writable: true);
        key?.DeleteValue(nombre, throwOnMissingValue: false);
    }
}

internal static class InicioConWindows
{
    internal const string NombreValor = "Zorginta.CotorrIA";
    internal const string NombreValorAnterior = "Zorginta.Bardeador";
    private static readonly IAlmacenInicioConWindows AlmacenPorDefecto = new AlmacenRegistroInicioConWindows();
    private static string Comando => ComandoPara(Application.ExecutablePath);

    internal static string ComandoPara(string rutaEjecutable) => $"\"{rutaEjecutable}\"";

    public static bool EstaActivado() => EstaActivado(AlmacenPorDefecto, Comando);

    internal static bool EstaActivado(IAlmacenInicioConWindows almacen, string comando)
    {
        var valor = almacen.Leer(NombreValor);
        return string.Equals(valor, comando, StringComparison.OrdinalIgnoreCase);
    }

    public static void Cambiar(bool activado) => Cambiar(activado, AlmacenPorDefecto, Comando);

    internal static void Cambiar(bool activado, IAlmacenInicioConWindows almacen, string comando)
    {
        if (activado)
        {
            almacen.Escribir(NombreValor, comando);
            return;
        }

        almacen.Borrar(NombreValor);
        almacen.Borrar(NombreValorAnterior);
    }

    public static void MigrarValorAnterior() => MigrarValorAnterior(AlmacenPorDefecto, Comando);

    internal static void MigrarValorAnterior(IAlmacenInicioConWindows almacen, string comando)
    {
        if (almacen.Leer(NombreValorAnterior) is null)
            return;

        almacen.Escribir(NombreValor, comando);
        almacen.Borrar(NombreValorAnterior);
    }
}
