using TwitchTtsApp;

namespace TwitchTtsGui.VentanaNueva;

public enum ResultadoCambiosSinGuardar
{
    Guardar,
    Descartar,
    Cancelar
}

internal sealed class DialogoCambiosSinGuardar : Form
{
    private const string TituloPredeterminado = "Cambios sin guardar";
    private const string MensajePredeterminado = "Hay cambios sin guardar en esta pestaña.";

    private readonly Label mensaje = new();
    private readonly TableLayoutPanel panelBotones = new();
    private readonly Button guardar = BotonesNuevos.Crear("Guardar", 100);
    private readonly Button descartar = BotonesNuevos.Crear("Descartar", 100);
    private readonly Button cancelar = BotonesNuevos.Crear("Cancelar", 100);
    private readonly TableLayoutPanel root = new();

    public ResultadoCambiosSinGuardar Resultado { get; private set; } =
        ResultadoCambiosSinGuardar.Cancelar;

    public DialogoCambiosSinGuardar(string? textoMensaje = null)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = TituloPredeterminado;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;
        ClientSize = new Size(LogicalToDeviceUnits(440), LogicalToDeviceUnits(170));
        MinimumSize = new Size(LogicalToDeviceUnits(360), LogicalToDeviceUnits(150));

        root.Dock = DockStyle.Fill;
        root.ColumnCount = 1;
        root.RowCount = 2;
        root.Padding = new Padding(
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16));
        root.Margin = Padding.Empty;
        root.BackColor = UiColors.Background;
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        mensaje.Name = "mensajeCambios";
        mensaje.AutoSize = false;
        mensaje.Dock = DockStyle.Fill;
        mensaje.TextAlign = ContentAlignment.MiddleLeft;
        mensaje.ForeColor = UiColors.Text;
        mensaje.BackColor = Color.Transparent;
        mensaje.Margin = Padding.Empty;

        panelBotones.Name = "botonesCambios";
        panelBotones.Dock = DockStyle.Fill;
        panelBotones.AutoSize = true;
        panelBotones.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        panelBotones.ColumnCount = 3;
        panelBotones.RowCount = 1;
        panelBotones.Margin = new Padding(0, LogicalToDeviceUnits(12), 0, 0);
        panelBotones.BackColor = Color.Transparent;
        for (var i = 0; i < 3; i++)
            panelBotones.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
        panelBotones.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        ConfigurarBoton(guardar, "guardarCambios");
        ConfigurarBoton(descartar, "descartarCambios");
        ConfigurarBoton(cancelar, "cancelarCambios");

        guardar.Click += (_, _) => Responder(ResultadoCambiosSinGuardar.Guardar);
        descartar.Click += (_, _) => Responder(ResultadoCambiosSinGuardar.Descartar);
        cancelar.Click += (_, _) => Responder(ResultadoCambiosSinGuardar.Cancelar);

        panelBotones.Controls.Add(guardar, 0, 0);
        panelBotones.Controls.Add(descartar, 1, 0);
        panelBotones.Controls.Add(cancelar, 2, 0);

        root.Controls.Add(mensaje, 0, 0);
        root.Controls.Add(panelBotones, 0, 1);
        Controls.Add(root);

        // Valores por defecto seguros: Enter y Esc no guardan ni descartan.
        AcceptButton = cancelar;
        CancelButton = cancelar;
        ActiveControl = cancelar;

        EstablecerMensaje(textoMensaje ?? MensajePredeterminado);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TemaUi.ApplyWindowTheme(this);
    }

    public static ResultadoCambiosSinGuardar Mostrar(
        IWin32Window? propietario,
        string? textoMensaje = null)
    {
        using var dialogo = new DialogoCambiosSinGuardar(textoMensaje);
        if (propietario is null)
            dialogo.ShowDialog();
        else
            dialogo.ShowDialog(propietario);
        return dialogo.Resultado;
    }

    internal void EstablecerMensaje(string? texto)
    {
        var nuevo = texto ?? "";
        if (string.Equals(mensaje.Text, nuevo, StringComparison.Ordinal))
            return;

        mensaje.Text = nuevo;
        Recalcular();
    }

    internal void Recalcular()
    {
        if (IsDisposed || Disposing || root.IsDisposed)
            return;

        var anchoInterior = Math.Max(
            LogicalToDeviceUnits(120),
            ClientSize.Width - root.Padding.Horizontal - mensaje.Margin.Horizontal);
        var altoTexto = TextRenderer.MeasureText(
            mensaje.Text,
            mensaje.Font,
            new Size(anchoInterior, int.MaxValue),
            TextFormatFlags.WordBreak).Height;
        var altoMinimoTexto = LogicalToDeviceUnits(64);
        var altoBotones = LogicalToDeviceUnits(40);
        var alto = root.Padding.Vertical +
            Math.Max(altoMinimoTexto, altoTexto) +
            panelBotones.Margin.Vertical +
            altoBotones;
        var nuevoAlto = Math.Max(MinimumSize.Height, alto);
        if (ClientSize.Height != nuevoAlto)
            ClientSize = new Size(ClientSize.Width, nuevoAlto);

        root.PerformLayout();
    }

    private void ConfigurarBoton(Button boton, string nombre)
    {
        boton.Name = nombre;
        boton.AutoSize = false;
        boton.Height = LogicalToDeviceUnits(34);
        boton.MinimumSize = new Size(LogicalToDeviceUnits(80), LogicalToDeviceUnits(34));
        boton.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        boton.Margin = new Padding(
            LogicalToDeviceUnits(4),
            LogicalToDeviceUnits(2),
            LogicalToDeviceUnits(4),
            LogicalToDeviceUnits(2));
    }

    private void Responder(ResultadoCambiosSinGuardar resultado)
    {
        Resultado = resultado;
        DialogResult = resultado == ResultadoCambiosSinGuardar.Cancelar
            ? DialogResult.Cancel
            : DialogResult.OK;
        Close();
    }
}
