using System.Runtime.InteropServices;
using System.Text;
using TwitchTtsApp;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaMemoria : UserControl, IPestanaConCambios
{
    private const int EM_GETLINECOUNT = 0x00BA;
    private const int EM_LINESCROLL = 0x00B6;

    private readonly AppConfig config;
    private readonly AiHistory historial;
    private readonly AiMemory memoria;
    private readonly AppLogger? logger;
    private readonly Action guardarConfig;
    private readonly TextBox historialTexto = new();
    private readonly NumericUpDown intercambios = new();
    private readonly Label estado = new();
    private int refrescoPendiente;
    private bool suscripto;
    private int intercambiosGuardados;

    public PestanaMemoria(
        AppConfig config,
        AiHistory historial,
        AiMemory memoria,
        AppLogger? logger = null,
        Action? guardarConfig = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.historial = historial ?? throw new ArgumentNullException(nameof(historial));
        this.memoria = memoria ?? throw new ArgumentNullException(nameof(memoria));
        this.logger = logger;
        this.guardarConfig = guardarConfig ?? config.Save;

        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 10,
            Padding = new Padding(16),
            BackColor = UiColors.Background
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var estilos = new EstilosAjustes(this);

        layout.Controls.Add(CrearTitulo("Historial de respuestas"), 0, 0);
        layout.Controls.Add(CrearAyuda(
            "Registro de las últimas 200 respuestas de la IA guardadas en este equipo. " +
            "Es solo para consultar: no es lo que la IA recuerda y borrarlo no borra la memoria."), 0, 1);

        var historyButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = Color.Transparent
        };

        var actualizar = BotonesNuevos.Crear("Actualizar");
        actualizar.Name = "actualizarHistorial";
        actualizar.Click += (_, _) => RefrescarHistorial();

        var borrarHistorial = BotonesNuevos.Crear("Borrar historial");
        borrarHistorial.Name = "borrarHistorial";
        borrarHistorial.Click += (_, _) =>
        {
            historial.Clear();
            RefrescarHistorial();
        };

        historyButtons.Controls.Add(actualizar);
        historyButtons.Controls.Add(borrarHistorial);
        layout.Controls.Add(historyButtons, 0, 2);

        historialTexto.Name = "historial";
        historialTexto.Multiline = true;
        historialTexto.ReadOnly = true;
        historialTexto.ScrollBars = ScrollBars.Vertical;
        historialTexto.WordWrap = true;
        historialTexto.Dock = DockStyle.Fill;
        historialTexto.BackColor = UiColors.Input;
        historialTexto.ForeColor = UiColors.Text;
        historialTexto.BorderStyle = BorderStyle.FixedSingle;
        historialTexto.Margin = new Padding(0, 0, 0, 12);
        TemaScrollbars.Aplicar(historialTexto);
        historialTexto.HandleCreated += (_, _) => RefrescarHistorial();
        layout.Controls.Add(historialTexto, 0, 3);

        layout.Controls.Add(estilos.CrearSeparador(), 0, 4);
        layout.Controls.Add(CrearTitulo("Memoria de la IA"), 0, 5);
        layout.Controls.Add(CrearAyuda(
            "Últimos intercambios que la IA recuerda por usuario (hasta 10 por usuario). " +
            "Borrar la memoria hace que la IA deje de recordar conversaciones anteriores; " +
            "no borra el historial."), 0, 6);

        var borrarMemoria = BotonesNuevos.Crear("Borrar memoria");
        borrarMemoria.Name = "borrarMemoria";
        borrarMemoria.Click += (_, _) =>
        {
            var confirm = MessageBox.Show(
                this,
                "¿Borrar la memoria de todos los usuarios? La IA dejará de recordar sus conversaciones anteriores.",
                "Borrar memoria",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm == DialogResult.Yes)
                memoria.Clear();
        };
        layout.Controls.Add(borrarMemoria, 0, 7);

        var fieldLabel = new Label
        {
            Text = "Intercambios anteriores que recuerda por usuario (0 = sin memoria)",
            AutoSize = true,
            ForeColor = UiColors.Text,
            Margin = new Padding(0, 6, 0, 4)
        };
        layout.Controls.Add(fieldLabel, 0, 8);

        var saveRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 0),
            BackColor = Color.Transparent
        };
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110f));
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        intercambios.Name = "intercambios";
        intercambios.Minimum = 0;
        intercambios.Maximum = 10;
        intercambios.Value = Math.Clamp(config.AiMemoryExchanges, 0, 10);
        intercambios.Width = 100;
        intercambios.BackColor = UiColors.Input;
        intercambios.ForeColor = UiColors.Text;
        intercambios.BorderStyle = BorderStyle.FixedSingle;
        intercambios.TextAlign = HorizontalAlignment.Center;
        intercambios.Margin = new Padding(0, 8, 8, 2);
        TemaNumeros.Aplicar(intercambios);
        intercambiosGuardados = NormalizarIntercambios((int)intercambios.Value);

        var guardar = BotonesNuevos.Crear("Guardar");
        guardar.Name = "guardarMemoria";
        guardar.Click += (_, _) => GuardarIntercambios();

        estado.Name = "estado";
        estado.AutoSize = false;
        estado.Dock = DockStyle.Fill;
        estado.Height = 40;
        estado.AutoEllipsis = true;
        estado.TextAlign = ContentAlignment.MiddleLeft;
        estado.ForeColor = UiColors.Muted;
        estado.Margin = new Padding(10, 2, 0, 2);

        saveRow.Controls.Add(intercambios, 0, 0);
        saveRow.Controls.Add(guardar, 1, 0);
        saveRow.Controls.Add(estado, 2, 0);
        layout.Controls.Add(saveRow, 0, 9);

        var aplicandoAlineacion = false;
        void AjustarAnchoColumna()
        {
            if (aplicandoAlineacion || IsDisposed || layout.IsDisposed)
                return;

            var disponible = layout.ClientSize.Width;
            if (disponible <= 0)
                return;

            var nuevo = EstilosAjustes.CalcularPaddingColumna(
                this,
                layout.Padding,
                disponible,
                out _);
            if (layout.Padding == nuevo)
                return;

            aplicandoAlineacion = true;
            try
            {
                layout.Padding = nuevo;
            }
            finally
            {
                aplicandoAlineacion = false;
            }
        }

        layout.ClientSizeChanged += (_, _) => AjustarAnchoColumna();
        Controls.Add(layout);
        AjustarAnchoColumna();
    }

    public bool HayCambios =>
        NormalizarIntercambios((int)intercambios.Value) != intercambiosGuardados;

    public bool GuardarCambios() => GuardarIntercambios();

    public void DescartarCambios()
    {
        intercambios.Value = intercambiosGuardados;
        estado.Text = "";
        estado.ForeColor = UiColors.Muted;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        if (!suscripto)
        {
            historial.Changed += OnHistorialChanged;
            suscripto = true;
        }

        RefrescarHistorial();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Desuscribir();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Desuscribir();
        base.Dispose(disposing);
    }

    private Label CrearTitulo(string texto) => new()
    {
        Text = texto,
        AutoSize = true,
        Font = new Font(Font, FontStyle.Bold),
        ForeColor = UiColors.Text,
        BackColor = Color.Transparent,
        Margin = new Padding(0, LogicalToDeviceUnits(2), 0, LogicalToDeviceUnits(6))
    };

    private static Label CrearAyuda(string texto) => new()
    {
        Text = texto,
        AutoSize = true,
        MaximumSize = new Size(640, 0),
        ForeColor = UiColors.Muted,
        Margin = new Padding(0, 0, 0, 6)
    };

    private void Desuscribir()
    {
        if (!suscripto)
            return;

        historial.Changed -= OnHistorialChanged;
        suscripto = false;
    }

    private void OnHistorialChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing)
            return;

        ProgramarRefresco();
    }

    private void ProgramarRefresco()
    {
        if (Interlocked.Exchange(ref refrescoPendiente, 1) == 1)
            return;

        if (!IsHandleCreated || IsDisposed)
        {
            Interlocked.Exchange(ref refrescoPendiente, 0);
            return;
        }

        try
        {
            BeginInvoke(new Action(EjecutarRefresco));
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref refrescoPendiente, 0);
        }
    }

    private void EjecutarRefresco()
    {
        Interlocked.Exchange(ref refrescoPendiente, 0);

        if (IsDisposed || Disposing || !IsHandleCreated)
            return;

        RefrescarHistorial();
    }

    private void RefrescarHistorial()
    {
        if (IsDisposed || Disposing)
            return;

        var texto = FormatearHistorial(historial.GetAll());
        if (!historialTexto.IsHandleCreated)
        {
            historialTexto.Text = texto;
            return;
        }

        historialTexto.Text = texto;
        IrAlInicioDelTexto();
    }

    private static string FormatearHistorial(IReadOnlyList<AiHistoryEntry> entries)
    {
        if (entries.Count == 0)
            return "";

        var builder = new StringBuilder();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (builder.Length > 0)
                builder.AppendLine();
            builder.Append('[')
                .Append(entry.Timestamp.ToString("HH:mm:ss"))
                .Append("] ")
                .Append(entry.User)
                .Append(": ")
                .AppendLine(entry.Question);
            builder.Append("-> ");
            switch (entry.Result)
            {
                case AiHistoryResult.Respuesta:
                    builder.AppendLine(entry.Response);
                    break;
                case AiHistoryResult.FraseDeError:
                    builder.AppendLine("(frase de error)");
                    break;
                default:
                    builder.AppendLine("(silencio)");
                    break;
            }
        }
        return builder.ToString();
    }

    private void IrAlInicioDelTexto()
    {
        if (!historialTexto.IsHandleCreated)
            return;

        historialTexto.SelectionStart = 0;
        historialTexto.SelectionLength = 0;

        var totalLineas = (int)SendMessage(
            historialTexto.Handle,
            EM_GETLINECOUNT,
            IntPtr.Zero,
            IntPtr.Zero);
        if (totalLineas > 0)
        {
            SendMessage(
                historialTexto.Handle,
                EM_LINESCROLL,
                IntPtr.Zero,
                (IntPtr)(-totalLineas));
        }
    }

    private bool GuardarIntercambios()
    {
        var anterior = config.AiMemoryExchanges;
        var nuevo = NormalizarIntercambios((int)intercambios.Value);
        config.AiMemoryExchanges = nuevo;

        try
        {
            guardarConfig();
            intercambiosGuardados = nuevo;
            estado.Text = "Guardado";
            estado.ForeColor = UiColors.Success;
            return true;
        }
        catch (Exception ex)
        {
            config.AiMemoryExchanges = anterior;
            logger?.Log("MEMORIA_GUARDAR", ex.GetType().Name);
            estado.Text = "No se pudo guardar la configuración.";
            estado.ForeColor = UiColors.Error;
            return false;
        }
    }

    private static int NormalizarIntercambios(int valor) => Math.Clamp(valor, 0, 10);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(
        IntPtr hWnd,
        int msg,
        IntPtr wParam,
        IntPtr lParam);
}
