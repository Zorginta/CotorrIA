namespace TwitchTtsGui.VentanaNueva;

internal interface IPestanaConCambios
{
    bool HayCambios { get; }

    bool GuardarCambios();

    void DescartarCambios();
}
