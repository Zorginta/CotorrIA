namespace TwitchTtsGui.VentanaNueva;

internal static class LogicaBandeja
{
    public static bool PuedeCerrarDesdeBandeja(
        bool isDisposed,
        bool disposing,
        bool cierreEnCurso,
        bool cierrePermitido,
        bool resolviendoCambios) =>
        !isDisposed
        && !disposing
        && !cierreEnCurso
        && !cierrePermitido
        && !resolviendoCambios;

    public static bool DebeRestaurarAntesDeConfirmar(
        bool visible,
        bool minimizada,
        bool hayCambios) =>
        hayCambios && (!visible || minimizada);

    public static bool DebeOcultarAlMinimizar(
        bool mostrandoDesdeBandeja,
        bool minimizada,
        bool bandejaVisible,
        bool cierreEnCurso,
        bool cierrePermitido,
        bool resolviendoCambios) =>
        !mostrandoDesdeBandeja
        && minimizada
        && bandejaVisible
        && !cierreEnCurso
        && !cierrePermitido
        && !resolviendoCambios;

    public static bool DebeRestaurarEstadoAlMostrar(
        bool oculta,
        bool minimizada) =>
        oculta || minimizada;

    public static bool DebeMaximizarAlMostrar(
        bool oculta,
        bool minimizada,
        bool ultimaNoMinimizadaMaximizada) =>
        (oculta || minimizada) && ultimaNoMinimizadaMaximizada;
}
