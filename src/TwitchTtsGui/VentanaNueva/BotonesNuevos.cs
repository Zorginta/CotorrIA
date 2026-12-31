namespace TwitchTtsGui.VentanaNueva;

internal static class BotonesNuevos
{
    public static Button Crear(string texto, int anchoMinimo = 140)
    {
        var button = new Button
        {
            Text = texto,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(anchoMinimo, 32),
            Padding = new Padding(12, 0, 12, 0),
            Margin = new Padding(0, 2, 8, 2),
            BackColor = UiColors.RaisedSurface,
            ForeColor = UiColors.Text,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
            Tag = "secondary"
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = UiColors.SelectedNavigation;
        button.FlatAppearance.MouseDownBackColor = UiColors.SelectedNavigation;
        return button;
    }
}
