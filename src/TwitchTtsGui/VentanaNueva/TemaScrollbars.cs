namespace TwitchTtsGui.VentanaNueva;

// Aplica la barra de scroll del tema solo a los controles indicados de la ventana principal.
internal static class TemaScrollbars
{
    public static void Aplicar(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        TemaUi.ApplyScrollbarTheme(control);
    }
}
