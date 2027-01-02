using TwitchTtsApp;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaPersonalidad : UserControl, IPestanaConCambios
{
    private readonly AppConfig config;
    private readonly AppLogger? logger;
    private readonly Action guardarConfig;
    private readonly TextBox personalidad = new();
    private readonly TextBox notas = new();
    private readonly Label estado = new();
    private string personalidadGuardada = "";
    private string notasGuardadas = "";

    public PestanaPersonalidad(
        AppConfig config,
        AppLogger? logger = null,
        Action? guardarConfig = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.logger = logger;
        this.guardarConfig = guardarConfig ?? config.Save;

        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            Padding = new Padding(16),
            BackColor = UiColors.Background
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var estilos = new EstilosAjustes(this);

        layout.Controls.Add(CrearTitulo("Personalidad"), 0, 0);
        layout.Controls.Add(CrearAyuda("Se envía en cada pedido a la IA. Podés editarla o dejarla vacía."), 0, 1);

        ConfigurarTextBox(personalidad, "personalidad");
        personalidad.Text = config.AiPersonality;
        layout.Controls.Add(personalidad, 0, 2);

        var restore = BotonesNuevos.Crear("Restaurar ejemplo");
        restore.Name = "restaurarEjemplo";
        restore.Click += (_, _) => personalidad.Text = AppConfig.DefaultAiPersonality;
        layout.Controls.Add(restore, 0, 3);

        layout.Controls.Add(estilos.CrearSeparador(), 0, 4);
        layout.Controls.Add(CrearTitulo("Notas por usuario"), 0, 5);
        layout.Controls.Add(CrearAyuda(
            "Una línea por usuario: nombre: nota. Ej: usuario_ejemplo: espectador habitual, " +
            "participa seguido en el chat. Evitá datos personales sensibles."), 0, 6);

        ConfigurarTextBox(notas, "notas");
        notas.Text = config.AiUserNotes;
        layout.Controls.Add(notas, 0, 7);

        personalidadGuardada = personalidad.Text;
        notasGuardadas = notas.Text;

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Color.Transparent
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var save = BotonesNuevos.Crear("Guardar");
        save.Name = "guardar";
        save.Click += (_, _) => { Guardar(); };

        estado.Name = "estado";
        estado.AutoSize = false;
        estado.Dock = DockStyle.Fill;
        estado.Height = 40;
        estado.AutoEllipsis = true;
        estado.TextAlign = ContentAlignment.MiddleLeft;
        estado.ForeColor = UiColors.Muted;
        estado.Margin = new Padding(10, 2, 0, 2);

        bottom.Controls.Add(save, 0, 0);
        bottom.Controls.Add(estado, 1, 0);
        layout.Controls.Add(bottom, 0, 8);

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

    private static void ConfigurarTextBox(TextBox textBox, string name)
    {
        textBox.Name = name;
        textBox.Multiline = true;
        textBox.AcceptsReturn = true;
        textBox.ScrollBars = ScrollBars.Vertical;
        textBox.WordWrap = true;
        textBox.Dock = DockStyle.Fill;
        textBox.BackColor = UiColors.Input;
        textBox.ForeColor = UiColors.Text;
        textBox.BorderStyle = BorderStyle.FixedSingle;
        textBox.Margin = new Padding(0, 4, 0, 10);
        TemaScrollbars.Aplicar(textBox);
    }

    public bool HayCambios =>
        !string.Equals(personalidad.Text, personalidadGuardada, StringComparison.Ordinal) ||
        !string.Equals(notas.Text, notasGuardadas, StringComparison.Ordinal);

    public bool GuardarCambios() => Guardar();

    public void DescartarCambios()
    {
        personalidad.Text = personalidadGuardada;
        notas.Text = notasGuardadas;
        estado.Text = "";
        estado.ForeColor = UiColors.Muted;
    }

    private bool Guardar()
    {
        var personalidadAnterior = config.AiPersonality;
        var notasAnteriores = config.AiUserNotes;
        config.AiPersonality = personalidad.Text;
        config.AiUserNotes = notas.Text;

        try
        {
            guardarConfig();
            personalidadGuardada = personalidad.Text;
            notasGuardadas = notas.Text;
            estado.Text = "Guardado";
            estado.ForeColor = UiColors.Success;
            return true;
        }
        catch (Exception ex)
        {
            config.AiPersonality = personalidadAnterior;
            config.AiUserNotes = notasAnteriores;
            logger?.LogException("PERSONALIDAD_GUARDAR", ex);
            estado.Text = "No se pudo guardar la configuración.";
            estado.ForeColor = UiColors.Error;
            return false;
        }
    }
}
