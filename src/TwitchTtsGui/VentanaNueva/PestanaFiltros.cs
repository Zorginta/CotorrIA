using TwitchTtsApp;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaFiltros : UserControl, IPestanaConCambios
{
    private readonly AppConfig config;
    private readonly AppLogger? logger;
    private readonly Action guardarConfig;
    private readonly NumericUpDown largoMaximo = new();
    private readonly CampoTexto palabrasProhibidas = new();
    private readonly CampoTexto usuariosBloqueados = new();
    private readonly CampoTexto botsIgnorados = new();
    private readonly Label estado = new();
    private readonly EstilosAjustes estilos;
    private int largoMaximoGuardado;
    private List<string> palabrasGuardadas = [];
    private List<string> usuariosGuardados = [];
    private List<string> botsGuardados = [];

    public PestanaFiltros(
        AppConfig config,
        AppLogger? logger = null,
        Action? guardarConfig = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.logger = logger;
        this.guardarConfig = guardarConfig ?? config.Save;
        estilos = new EstilosAjustes(this);

        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var scroll = new ControlScrollDiscord
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };

        var columna = new ColumnaAjustes
        {
            Dock = DockStyle.Top,
            Padding = new Padding(Escalar(16), Escalar(12), Escalar(16), Escalar(12)),
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };

        var fuenteTitulo = new Font(Font, FontStyle.Bold);

        Label CrearEtiquetaSimple(string texto) => new()
        {
            Text = texto,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        void AgregarTitulo(string texto, bool primero = false)
        {
            if (!primero)
                columna.AgregarSuelto(estilos.CrearSeparador());
            columna.AgregarSuelto(CrearTituloSeccion(texto, fuenteTitulo));
        }
        void AgregarAyuda(string texto) => columna.AgregarSuelto(CrearAyuda(texto));
        void AgregarBloque(string etiqueta, Control control) =>
            columna.AgregarBloque(CrearEtiquetaSimple(etiqueta), control, 4, 6);
        void AgregarFila(string etiqueta, Control control) =>
            columna.AgregarFila(CrearEtiquetaSimple(etiqueta), control, 300, 12, 6);

        largoMaximo.Name = "largoMaximo";
        ConfigurarNumero(largoMaximo, 1, 1000, config.MaxCharacters);

        palabrasProhibidas.Name = "palabrasProhibidas";
        palabrasProhibidas.Text = string.Join(", ", config.BlockedWords ?? []);
        ConfigurarTexto(palabrasProhibidas);

        usuariosBloqueados.Name = "usuariosBloqueados";
        usuariosBloqueados.Text = string.Join(", ", config.BlockedUsers ?? []);
        ConfigurarTexto(usuariosBloqueados);

        botsIgnorados.Name = "botsIgnorados";
        botsIgnorados.Text = string.Join(", ", config.IgnoredBots ?? []);
        ConfigurarTexto(botsIgnorados);

        largoMaximoGuardado = NormalizarLargoMaximo((int)largoMaximo.Value);
        palabrasGuardadas = SepararLista(palabrasProhibidas.Text);
        usuariosGuardados = SepararLista(usuariosBloqueados.Text);
        botsGuardados = SepararLista(botsIgnorados.Text);

        AgregarTitulo("Filtros", primero: true);

        AgregarFila("Largo máximo por mensaje", largoMaximo);
        AgregarAyuda("De 1 a 1000 caracteres. El texto se recorta a ese largo.");

        AgregarBloque("Palabras prohibidas", palabrasProhibidas);
        AgregarAyuda("Separá las palabras con comas.");

        AgregarBloque("Usuarios bloqueados", usuariosBloqueados);
        AgregarAyuda("Separá los nombres con comas.");

        AgregarBloque("Bots ignorados", botsIgnorados);
        AgregarAyuda("Separá los nombres con comas.");

        var saveButton = BotonesNuevos.Crear("Guardar");
        saveButton.Name = "guardarFiltros";
        saveButton.Margin = Padding.Empty;
        saveButton.Anchor = AnchorStyles.Left;
        saveButton.Click += (_, _) => Guardar();

        estado.Name = "estadoFiltros";
        estado.AutoSize = false;
        estado.Dock = DockStyle.Fill;
        estado.Height = Escalar(40);
        estado.AutoEllipsis = true;
        estado.TextAlign = ContentAlignment.MiddleLeft;
        estado.ForeColor = UiColors.Muted;
        estado.BackColor = Color.Transparent;
        estado.Margin = new Padding(Escalar(10), 0, 0, 0);

        var saveRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(Escalar(16), Escalar(8), Escalar(16), Escalar(12)),
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        saveRow.Controls.Add(saveButton, 0, 0);
        saveRow.Controls.Add(estado, 1, 0);

        void AplicarPadding(Control control, Padding nuevo)
        {
            if (control.Padding != nuevo)
                control.Padding = nuevo;
        }

        var aplicandoAlineacion = false;
        void AjustarAlineacion()
        {
            if (aplicandoAlineacion || IsDisposed || scroll.IsDisposed || columna.IsDisposed)
                return;

            var disponible = scroll.ClientSize.Width;
            if (disponible <= 0)
                return;

            var paddingColumna = EstilosAjustes.CalcularPaddingColumna(
                this,
                columna.Padding,
                disponible,
                out var anchoInterior);
            var anchoGuardar = root.ClientSize.Width;
            if (anchoGuardar <= 0)
                anchoGuardar = disponible;
            var paddingGuardar = EstilosAjustes.PaddingLateralParaInterior(
                this,
                saveRow.Padding,
                anchoGuardar,
                anchoInterior);

            if (columna.Padding == paddingColumna && saveRow.Padding == paddingGuardar)
                return;

            aplicandoAlineacion = true;
            try
            {
                AplicarPadding(columna, paddingColumna);
                AplicarPadding(saveRow, paddingGuardar);
            }
            finally
            {
                aplicandoAlineacion = false;
            }
        }

        scroll.ClientSizeChanged += (_, _) => AjustarAlineacion();
        AjustarAlineacion();

        scroll.Contenido = columna;
        root.Controls.Add(scroll, 0, 0);
        root.Controls.Add(saveRow, 0, 1);
        Controls.Add(root);

        columna.FinalizarConstruccion();
        AjustarAlineacion();
    }

    private int Escalar(int pixelesLogicos) => estilos.Escalar(pixelesLogicos);

    private Label CrearTituloSeccion(string texto, Font fuente) => new()
    {
        Text = texto,
        AutoSize = true,
        Font = fuente,
        ForeColor = UiColors.Text,
        BackColor = Color.Transparent,
        Margin = new Padding(0, Escalar(2), 0, Escalar(6))
    };

    private Label CrearAyuda(string texto) => new()
    {
        Text = texto,
        AutoSize = true,
        ForeColor = UiColors.Muted,
        BackColor = Color.Transparent,
        Margin = new Padding(0, Escalar(2), 0, Escalar(10))
    };

    private void ConfigurarNumero(
        NumericUpDown input,
        int minimo,
        int maximo,
        int valor)
    {
        input.Minimum = minimo;
        input.Maximum = maximo;
        input.Value = Math.Clamp(valor, minimo, maximo);
        input.Width = Escalar(110);
        input.Anchor = AnchorStyles.Right;
        input.BackColor = UiColors.Input;
        input.ForeColor = UiColors.Text;
        input.BorderStyle = BorderStyle.FixedSingle;
        input.TextAlign = HorizontalAlignment.Center;
        input.Margin = Padding.Empty;
        TemaNumeros.Aplicar(input);
    }

    private void ConfigurarTexto(CampoTexto campo)
    {
        campo.AutoSize = false;
        campo.Height = Escalar(32);
        campo.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        campo.BackColor = UiColors.Input;
        campo.ForeColor = UiColors.Text;
        campo.Margin = Padding.Empty;
    }

    public bool HayCambios =>
        NormalizarLargoMaximo((int)largoMaximo.Value) != largoMaximoGuardado ||
        !ListasIguales(SepararLista(palabrasProhibidas.Text), palabrasGuardadas) ||
        !ListasIguales(SepararLista(usuariosBloqueados.Text), usuariosGuardados) ||
        !ListasIguales(SepararLista(botsIgnorados.Text), botsGuardados);

    public bool GuardarCambios() => Guardar();

    public void DescartarCambios()
    {
        largoMaximo.Value = largoMaximoGuardado;
        palabrasProhibidas.Text = string.Join(", ", palabrasGuardadas);
        usuariosBloqueados.Text = string.Join(", ", usuariosGuardados);
        botsIgnorados.Text = string.Join(", ", botsGuardados);
        estado.Text = "";
        estado.ForeColor = UiColors.Muted;
    }

    private bool Guardar()
    {
        var largoMaximoNuevo = NormalizarLargoMaximo((int)largoMaximo.Value);
        var palabrasNuevas = SepararLista(palabrasProhibidas.Text);
        var usuariosNuevos = SepararLista(usuariosBloqueados.Text);
        var botsNuevos = SepararLista(botsIgnorados.Text);

        var largoMaximoAnterior = config.MaxCharacters;
        var palabrasAnteriores = config.BlockedWords;
        var usuariosAnteriores = config.BlockedUsers;
        var botsAnteriores = config.IgnoredBots;

        config.MaxCharacters = largoMaximoNuevo;
        config.BlockedWords = palabrasNuevas;
        config.BlockedUsers = usuariosNuevos;
        config.IgnoredBots = botsNuevos;

        try
        {
            guardarConfig();
            largoMaximoGuardado = largoMaximoNuevo;
            palabrasGuardadas = palabrasNuevas;
            usuariosGuardados = usuariosNuevos;
            botsGuardados = botsNuevos;
            estado.Text = "Guardado";
            estado.ForeColor = UiColors.Success;
            return true;
        }
        catch (Exception ex)
        {
            config.MaxCharacters = largoMaximoAnterior;
            config.BlockedWords = palabrasAnteriores;
            config.BlockedUsers = usuariosAnteriores;
            config.IgnoredBots = botsAnteriores;
            logger?.Log("FILTROS_GUARDAR", ex.GetType().Name);
            estado.Text = "No se pudo guardar la configuración.";
            estado.ForeColor = UiColors.Error;
            return false;
        }
    }

    private static int NormalizarLargoMaximo(int valor) => Math.Clamp(valor, 1, 1000);

    private static bool ListasIguales(List<string> actuales, List<string> guardadas) =>
        actuales.Count == guardadas.Count &&
        actuales.SequenceEqual(guardadas, StringComparer.Ordinal);

    private static List<string> SepararLista(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
