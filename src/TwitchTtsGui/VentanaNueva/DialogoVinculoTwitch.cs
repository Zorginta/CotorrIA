using System.Diagnostics;
using TwitchTtsApp;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class DialogoVinculoTwitch : Form
{
    private const string Instruccion =
        "Se abrió Twitch en el navegador.\n\n" +
        "Ingresá este código si te lo solicita:";

    private const string InstruccionAbajo =
        "Autorizá el acceso en el navegador y después tocá Aceptar.";

    private readonly TaskCompletionSource<bool> completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenRegistration registration;
    private readonly Label instruccion = new();
    private readonly Label instruccionAbajo = new();
    private readonly TextBox codigo = new();
    private readonly TableLayoutPanel panelBotones = new();
    private readonly Button aceptar = BotonesNuevos.Crear("Aceptar", 100);
    private readonly Button cancelar = BotonesNuevos.Crear("Cancelar", 100);
    private readonly TableLayoutPanel root = new();

    private DialogoVinculoTwitch(string codigoUsuario, CancellationToken cancellationToken)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = "Vincular cuenta Twitch";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;
        ClientSize = new Size(LogicalToDeviceUnits(440), LogicalToDeviceUnits(190));
        MinimumSize = new Size(LogicalToDeviceUnits(360), LogicalToDeviceUnits(160));

        root.Dock = DockStyle.Fill;
        root.ColumnCount = 1;
        root.RowCount = 4;
        root.Padding = new Padding(
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16),
            LogicalToDeviceUnits(16));
        root.Margin = Padding.Empty;
        root.BackColor = UiColors.Background;
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(48)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(48)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(24)));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        instruccion.Name = "instruccionVinculo";
        instruccion.AutoSize = false;
        instruccion.Dock = DockStyle.Fill;
        instruccion.TextAlign = ContentAlignment.MiddleLeft;
        instruccion.ForeColor = UiColors.Text;
        instruccion.BackColor = Color.Transparent;
        instruccion.Margin = Padding.Empty;

        instruccionAbajo.Name = "instruccionVinculoAbajo";
        instruccionAbajo.AutoSize = false;
        instruccionAbajo.Dock = DockStyle.Fill;
        instruccionAbajo.TextAlign = ContentAlignment.MiddleLeft;
        instruccionAbajo.ForeColor = UiColors.Text;
        instruccionAbajo.BackColor = Color.Transparent;
        instruccionAbajo.Margin = Padding.Empty;

        codigo.Name = "codigoVinculo";
        codigo.ReadOnly = true;
        codigo.ShortcutsEnabled = true;
        codigo.BorderStyle = BorderStyle.FixedSingle;
        codigo.BackColor = UiColors.Input;
        codigo.ForeColor = UiColors.Text;
        codigo.Font = new Font(Font.FontFamily, 18f, FontStyle.Bold);
        codigo.TextAlign = HorizontalAlignment.Center;
        codigo.Dock = DockStyle.Fill;
        codigo.Margin = new Padding(0, LogicalToDeviceUnits(8), 0, LogicalToDeviceUnits(12));
        codigo.TabStop = false;

        panelBotones.Name = "botonesVinculo";
        panelBotones.Dock = DockStyle.Fill;
        panelBotones.AutoSize = true;
        panelBotones.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        panelBotones.ColumnCount = 2;
        panelBotones.RowCount = 1;
        panelBotones.Margin = new Padding(0, LogicalToDeviceUnits(8), 0, 0);
        panelBotones.BackColor = Color.Transparent;
        for (var i = 0; i < 2; i++)
            panelBotones.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        panelBotones.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        ConfigurarBoton(aceptar, "aceptarVinculo");
        ConfigurarBoton(cancelar, "cancelarVinculo");

        aceptar.Click += (_, _) => Responder(true);
        cancelar.Click += (_, _) => Responder(false);

        panelBotones.Controls.Add(aceptar, 0, 0);
        panelBotones.Controls.Add(cancelar, 1, 0);

        root.Controls.Add(instruccion, 0, 0);
        root.Controls.Add(codigo, 0, 1);
        root.Controls.Add(instruccionAbajo, 0, 2);
        root.Controls.Add(panelBotones, 0, 3);
        Controls.Add(root);

        AcceptButton = aceptar;
        CancelButton = cancelar;
        ActiveControl = aceptar;

        instruccion.Text = Instruccion;
        instruccionAbajo.Text = InstruccionAbajo;
        codigo.Text = codigoUsuario ?? "";
        Recalcular();

        FormClosed += (_, _) =>
        {
            registration.Dispose();
            completion.TrySetResult(false);
        };
        registration = cancellationToken.Register(CerrarPorCancelacion);
    }

    public Task<bool> Tarea => completion.Task;

    public static Task<bool> ConfirmarInicioSesionAsync(
        IWin32Window? propietario,
        TwitchOAuthService.DeviceLogin device,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<bool>(cancellationToken);

        if (propietario is Control control &&
            (control.IsDisposed || control.Disposing || !control.IsHandleCreated))
            return Task.FromResult(false);

        try
        {
            Process.Start(new ProcessStartInfo(device.VerificationUri)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            return Task.FromResult(false);
        }

        if (propietario is Control owner && owner.InvokeRequired)
        {
            var tcs = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                owner.BeginInvoke((MethodInvoker)(async () =>
                {
                    try
                    {
                        if (owner.IsDisposed || owner.Disposing)
                        {
                            tcs.TrySetResult(false);
                            return;
                        }

                        var tarea = MostrarAsync(
                            propietario, device.UserCode, cancellationToken);
                        var resultado = tarea is null ? false : await tarea;
                        tcs.TrySetResult(resultado);
                    }
                    catch
                    {
                        tcs.TrySetResult(false);
                    }
                }));
            }
            catch
            {
                tcs.TrySetResult(false);
            }
            return tcs.Task.WaitAsync(cancellationToken);
        }

        return MostrarAsync(propietario, device.UserCode, cancellationToken);
    }

    public static Task<bool> MostrarAsync(
        IWin32Window? propietario,
        string codigoUsuario,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(false);
        if (propietario is Control control &&
            (control.IsDisposed || control.Disposing || !control.IsHandleCreated))
            return Task.FromResult(false);

        var dialogo = new DialogoVinculoTwitch(codigoUsuario, cancellationToken);
        try
        {
            dialogo.StartPosition = propietario is null
                ? FormStartPosition.CenterScreen
                : FormStartPosition.Manual;
            dialogo.Show(propietario);
            if (propietario is not null)
                dialogo.CentrarSobre(propietario);
        }
        catch
        {
            dialogo.Dispose();
            return Task.FromResult(false);
        }

        return dialogo.Tarea;
    }

    internal void Recalcular()
    {
        if (IsDisposed || Disposing || root.IsDisposed)
            return;

        var anchoInterior = Math.Max(
            LogicalToDeviceUnits(160),
            ClientSize.Width - root.Padding.Horizontal -
            Math.Max(instruccion.Margin.Horizontal, instruccionAbajo.Margin.Horizontal));
        var altoInstruccion = MedirAltoTexto(instruccion, anchoInterior);
        var altoInstruccionAbajo = MedirAltoTexto(instruccionAbajo, anchoInterior);
        var altoCodigo = Math.Max(
            LogicalToDeviceUnits(48),
            codigo.PreferredHeight + codigo.Margin.Vertical + LogicalToDeviceUnits(2));
        root.RowStyles[0].Height = altoInstruccion;
        root.RowStyles[1].Height = altoCodigo;
        root.RowStyles[2].Height = altoInstruccionAbajo;
        var altoBotones = Math.Max(
            LogicalToDeviceUnits(40),
            panelBotones.PreferredSize.Height) + panelBotones.Margin.Vertical;
        var alto = root.Padding.Vertical +
            altoInstruccion +
            altoCodigo +
            altoInstruccionAbajo +
            altoBotones;
        var nuevoAlto = Math.Max(MinimumSize.Height, alto);
        if (ClientSize.Height != nuevoAlto)
            ClientSize = new Size(ClientSize.Width, nuevoAlto);

        root.PerformLayout();
    }

    private int MedirAltoTexto(Label etiqueta, int anchoInterior)
    {
        var alto = TextRenderer.MeasureText(
            etiqueta.Text,
            etiqueta.Font,
            new Size(anchoInterior, int.MaxValue),
            TextFormatFlags.WordBreak).Height;
        return alto + etiqueta.Margin.Vertical + LogicalToDeviceUnits(4);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Recalcular();
        TemaUi.ApplyWindowTheme(this);
    }

    private void CentrarSobre(IWin32Window propietario)
    {
        Rectangle area;
        if (propietario is Form form)
            area = form.Bounds;
        else if (propietario is Control control)
            area = control.RectangleToScreen(control.ClientRectangle);
        else
            area = Screen.FromHandle(propietario.Handle).WorkingArea;

        var trabajo = Screen.FromRectangle(area).WorkingArea;
        var x = area.Left + (area.Width - Width) / 2;
        var y = area.Top + (area.Height - Height) / 2;
        x = Math.Clamp(x, trabajo.Left, Math.Max(trabajo.Left, trabajo.Right - Width));
        y = Math.Clamp(y, trabajo.Top, Math.Max(trabajo.Top, trabajo.Bottom - Height));
        Location = new Point(x, y);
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

    private void Responder(bool resultado)
    {
        if (IsDisposed || Disposing)
            return;
        completion.TrySetResult(resultado);
        Close();
    }

    private void CerrarPorCancelacion()
    {
        if (IsDisposed || Disposing)
        {
            completion.TrySetResult(false);
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                if (IsHandleCreated)
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        completion.TrySetResult(false);
                        if (!IsDisposed && !Disposing)
                            Close();
                    }));
                }
                else
                {
                    completion.TrySetResult(false);
                }
                return;
            }

            completion.TrySetResult(false);
            if (!IsDisposed && !Disposing)
                Close();
        }
        catch (Exception)
        {
            completion.TrySetResult(false);
        }
    }
}
