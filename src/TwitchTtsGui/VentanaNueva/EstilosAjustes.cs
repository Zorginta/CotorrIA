using TwitchTtsApp;

namespace TwitchTtsGui.VentanaNueva;

// Piezas de presentacion para las pestanas con estilo de ajustes.
internal sealed class EstilosAjustes
{
    public const int AnchoMenuLogico = 200;
    public const int AnchoColumnaLogico = 680;
    public const int MargenLateralLogico = 16;
    public const int AnchoBandaContenidoLogico =
        AnchoColumnaLogico + MargenLateralLogico * 2;

    private readonly Control contexto;

    public EstilosAjustes(Control contexto)
    {
        this.contexto = contexto;
    }

    public int Escalar(int pixelesLogicos) => contexto.LogicalToDeviceUnits(pixelesLogicos);

    public static Padding CalcularPaddingColumna(
        Control contexto,
        Padding actual,
        int anchoDisponible,
        out int anchoInterior)
    {
        var margen = contexto.LogicalToDeviceUnits(MargenLateralLogico);
        var maximo = contexto.LogicalToDeviceUnits(AnchoColumnaLogico);
        anchoInterior = Math.Max(0, Math.Min(maximo, anchoDisponible - margen * 2));
        return PaddingLateralParaInterior(contexto, actual, anchoDisponible, anchoInterior);
    }

    public static Padding PaddingLateralParaInterior(
        Control contexto,
        Padding actual,
        int anchoContenedor,
        int anchoInterior)
    {
        var margen = contexto.LogicalToDeviceUnits(MargenLateralLogico);
        var derecha = Math.Max(margen, anchoContenedor - margen - anchoInterior);
        return new Padding(margen, actual.Top, derecha, actual.Bottom);
    }

    public Panel CrearSeparador() => new()
    {
        Height = Math.Max(1, Escalar(1)),
        BackColor = UiColors.Border,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(0, Escalar(18), 0, Escalar(4))
    };
}
