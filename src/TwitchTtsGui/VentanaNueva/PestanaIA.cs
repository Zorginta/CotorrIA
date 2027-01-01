using System.Diagnostics;
using System.Globalization;
using TwitchTtsApp;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaIA : UserControl, IPestanaConCambios
{
    private const string GoogleAiStudioKeyUrl = "https://aistudio.google.com/apikey";
    private const string DefaultReasoningLabel = "(por defecto)";
    private static readonly string[] AiReasoningOptions = { "minimal", "low", "medium", "high" };

    private readonly AppConfig config;
    private readonly AppConfig.AwsSecret secret;
    private readonly AppLogger? logger;
    private readonly Action guardarConfig;
    private readonly Action<AppConfig.AwsSecret> guardarSecret;
    private readonly Action? alGuardar;
    private readonly Func<string, string, string, string?, AppLogger?, IAiClient> crearCliente;
    private readonly Func<string, string, CancellationToken, Task<AiModelListResult>> listarModelos;
    private readonly CancellationTokenSource cancellation = new();
    private int cancellationDisposed;
    private int operacionEnCurso;

    private readonly ThemedComboBox primaryProvider = new();
    private readonly CampoTexto primaryBaseUrl = new();
    private readonly ThemedComboBox primaryModel = new();
    private readonly ThemedComboBox primaryReasoning = new();
    private readonly CampoTexto primaryApiKey = new();
    private readonly ThemedComboBox fallbackProvider = new();
    private readonly CampoTexto fallbackBaseUrl = new();
    private readonly ThemedComboBox fallbackModel = new();
    private readonly ThemedComboBox fallbackReasoning = new();
    private readonly CampoTexto fallbackApiKey = new();
    private readonly CampoTexto triggerCommand = new();
    private readonly ThemedComboBox responseMode = new();
    private readonly NumericUpDown minMessageLength = new();
    private readonly NumericUpDown minIntervalSeconds = new();
    private readonly NumericUpDown cooldownIaUsuario = new();
    private readonly CampoTexto errorPhrase = new();
    private readonly NumericUpDown maxPerMinute = new();
    private readonly NumericUpDown maxPerDay = new();
    private readonly NumericUpDown maxPerUserPerDay = new();
    private readonly CampoTexto temperature = new();
    private readonly NumericUpDown maxTokens = new();
    private readonly CheckBox chatNoticesEnabled = new();
    private readonly CampoTexto cooldownNoticeText = new();
    private readonly CampoTexto dailyLimitNoticeText = new();
    private readonly CheckBox forgetNoticeEnabled = new();
    private readonly CampoTexto forgetNoticeText = new();
    private readonly Button sendTestNoticeButton;
    private readonly Func<string, bool>? enviarAviso;
    private readonly Button primaryLoadModels;
    private readonly Button primaryTestButton;
    private readonly Button fallbackLoadModels;
    private readonly Button fallbackTestButton;
    private readonly Label saveStatus = new();
    private readonly Label primaryResultLabel;
    private readonly Label fallbackResultLabel;
    private readonly Label primaryKeyNotice;
    private readonly Label fallbackKeyNotice;
    private readonly EstilosAjustes estilos;
    private readonly EstadoClavesIa primaryKeys = new();
    private readonly EstadoClavesIa fallbackKeys = new();
    private string primaryProviderId = ProveedoresIaPresets.IdPersonalizado;
    private string fallbackProviderId = ProveedoresIaPresets.IdPersonalizado;

    private sealed class EstadoClavesIa
    {
        public Dictionary<string, string> Mapa { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> MapaGuardado { get; set; } = new(StringComparer.Ordinal);
        public string PropietarioUrl { get; set; } = "";
        public string AvisoTexto { get; set; } = "";
        public bool Sincronizando { get; set; }
    }

    private string primaryBaseUrlGuardada = "";
    private string primaryModelGuardado = "";
    private string primaryReasoningGuardado = "";
    private string fallbackBaseUrlGuardada = "";
    private string fallbackModelGuardado = "";
    private string fallbackReasoningGuardado = "";
    private string primaryApiKeyGuardada = "";
    private string fallbackApiKeyGuardada = "";
    private string triggerGuardado = "";
    private AiResponseMode responseModeGuardado;
    private int minMessageLengthGuardado;
    private int minIntervalSecondsGuardado;
    private int cooldownIaGuardado;
    private string errorPhraseGuardada = "";
    private int maxPerMinuteGuardado;
    private int maxPerDayGuardado;
    private int maxPerUserPerDayGuardado;
    private decimal temperatureGuardada;
    private decimal temperatureValida;
    private int maxTokensGuardado;
    private bool chatNoticesEnabledGuardado;
    private string cooldownNoticeTextGuardado = "";
    private string dailyLimitNoticeTextGuardado = "";
    private bool forgetNoticeEnabledGuardado;
    private string forgetNoticeTextGuardado = "";

    public PestanaIA(
        AppConfig config,
        AppConfig.AwsSecret secret,
        AppLogger? logger = null,
        Action? guardarConfig = null,
        Action<AppConfig.AwsSecret>? guardarSecret = null,
        Action? alGuardar = null,
        Func<string, string, string, string?, AppLogger?, IAiClient>? crearCliente = null,
        Func<string, string, CancellationToken, Task<AiModelListResult>>? listarModelos = null,
        Func<string, bool>? enviarAviso = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.secret = secret ?? throw new ArgumentNullException(nameof(secret));
        this.logger = logger;
        this.guardarConfig = guardarConfig ?? config.Save;
        this.guardarSecret = guardarSecret ?? SecretProtector.Save;
        this.alGuardar = alGuardar;
        this.enviarAviso = enviarAviso;
        this.crearCliente = crearCliente ?? ((baseUrl, apiKey, model, reasoningEffort, log) =>
            new OpenAiCompatibleClient(
                baseUrl, apiKey, model,
                reasoningEffort: reasoningEffort,
                logger: log));
        this.listarModelos = listarModelos ?? AiModelLister.ListAsync;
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
        void AgregarModelo(Control modelo, Control accion, Control opcion) =>
            columna.AgregarFilaModelo(CrearEtiquetaSimple("Modelo"), modelo, accion, opcion, 12, 6);
        void AgregarSuelto(Control control, int margenInferiorLogico)
        {
            control.Margin = new Padding(0, 0, 0, Escalar(margenInferiorLogico));
            columna.AgregarSuelto(control);
        }

        primaryProvider.Name = "principalProveedor";
        ConfigurarComboRazonamiento(primaryProvider);
        PoblarComboProveedores(primaryProvider);
        primaryProviderId = SeleccionarProveedorPorUrl(primaryProvider, config.AiPrimaryBaseUrl);

        primaryBaseUrl.Name = "principalBaseUrl";
        primaryBaseUrl.Text = config.AiPrimaryBaseUrl;
        ConfigurarTexto(primaryBaseUrl);

        primaryModel.Name = "principalModelo";
        ConfigurarComboModelo(primaryModel);
        primaryModel.Text = config.AiPrimaryModel;

        primaryReasoning.Name = "principalRazonamiento";
        ConfigurarComboRazonamiento(primaryReasoning);
        PopulateReasoningCombo(primaryReasoning, config.AiPrimaryReasoningEffort);

        primaryApiKey.Name = "principalClaveApi";
        primaryApiKey.UseSystemPasswordChar = true;
        ConfigurarTexto(primaryApiKey);
        InicializarClavesSeccion(
            primaryKeys, secret.AiPrimaryProviderKeys,
            config.AiPrimaryBaseUrl, secret.AiPrimaryApiKey, primaryApiKey);

        fallbackProvider.Name = "respaldoProveedor";
        ConfigurarComboRazonamiento(fallbackProvider);
        PoblarComboProveedores(fallbackProvider);
        fallbackProviderId = SeleccionarProveedorPorUrl(fallbackProvider, config.AiFallbackBaseUrl);

        fallbackBaseUrl.Name = "respaldoBaseUrl";
        fallbackBaseUrl.Text = config.AiFallbackBaseUrl;
        ConfigurarTexto(fallbackBaseUrl);

        fallbackModel.Name = "respaldoModelo";
        ConfigurarComboModelo(fallbackModel);
        fallbackModel.Text = config.AiFallbackModel;

        fallbackReasoning.Name = "respaldoRazonamiento";
        ConfigurarComboRazonamiento(fallbackReasoning);
        PopulateReasoningCombo(fallbackReasoning, config.AiFallbackReasoningEffort);

        fallbackApiKey.Name = "respaldoClaveApi";
        fallbackApiKey.UseSystemPasswordChar = true;
        ConfigurarTexto(fallbackApiKey);
        InicializarClavesSeccion(
            fallbackKeys, secret.AiFallbackProviderKeys,
            config.AiFallbackBaseUrl, secret.AiFallbackApiKey, fallbackApiKey);

        triggerCommand.Name = "disparadorComando";
        triggerCommand.Text = AiTriggerValidator.Normalize(config.AiTrigger);
        ConfigurarTexto(triggerCommand);

        responseMode.Name = "modoRespuesta";
        ConfigurarComboRazonamiento(responseMode);
        responseMode.Items.Clear();
        responseMode.Items.Add("Solo el comando");
        responseMode.Items.Add("Todo el chat");
        responseMode.SelectedIndex =
            config.AiResponseMode == AiResponseMode.AllChat ? 1 : 0;

        minMessageLength.Name = "minimoCaracteres";
        ConfigurarNumero(minMessageLength, 0, 50, config.AiMinMessageLength);

        minIntervalSeconds.Name = "intervaloMinimo";
        ConfigurarNumero(minIntervalSeconds, 0, 600, config.AiMinIntervalSeconds);

        cooldownIaUsuario.Name = "cooldownIaUsuario";
        ConfigurarNumero(cooldownIaUsuario, 0, 3600, config.CooldownSeconds);

        errorPhrase.Name = "fraseError";
        errorPhrase.MaxLength = 200;
        errorPhrase.Text = config.AiErrorPhrase ?? "";
        ConfigurarTexto(errorPhrase);

        maxPerMinute.Name = "maximoPorMinuto";
        ConfigurarNumero(maxPerMinute, 0, 120, config.AiMaxPerMinute);

        maxPerDay.Name = "maximoPorDia";
        ConfigurarNumero(maxPerDay, 0, 100000, config.AiMaxPerDay);

        maxPerUserPerDay.Name = "maximoPorUsuarioPorDia";
        ConfigurarNumero(maxPerUserPerDay, 0, 100000, config.AiMaxPerUserPerDay);

        var temperatura = double.IsNaN(config.AiTemperature)
            ? 0.9
            : Math.Clamp(config.AiTemperature, 0.0, 2.0);
        temperature.Name = "temperatura";
        temperature.MaxLength = 10;
        ConfigurarTexto(temperature);
        temperature.Width = Escalar(110);
        temperature.Anchor = AnchorStyles.Right;
        temperature.TextAlign = HorizontalAlignment.Center;
        temperatureValida = TemperaturaIa.Normalizar((decimal)temperatura);
        temperature.Text = TemperaturaIa.Formatear(temperatureValida);
        temperature.AlPerderFoco += (_, _) => NormalizarCampoTemperatura();

        maxTokens.Name = "maximoTokens";
        ConfigurarNumero(maxTokens, 20, 1000, config.AiMaxTokens);

        ConfigurarCheck(
            chatNoticesEnabled, "avisosIaChat",
            "Escribir avisos en el chat de Twitch", config.AiChatNoticesEnabled);

        cooldownNoticeText.Name = "avisoCooldown";
        cooldownNoticeText.Text = config.AiCooldownNoticeText ?? "";
        ConfigurarTexto(cooldownNoticeText);

        dailyLimitNoticeText.Name = "avisoTopeDiario";
        dailyLimitNoticeText.Text = config.AiDailyLimitNoticeText ?? "";
        ConfigurarTexto(dailyLimitNoticeText);

        ConfigurarCheck(
            forgetNoticeEnabled, "avisarOlvidame",
            "Avisar al usar !olvidame", config.AiForgetNoticeEnabled);

        forgetNoticeText.Name = "avisoOlvidame";
        forgetNoticeText.Text = config.AiForgetNoticeText ?? "";
        ConfigurarTexto(forgetNoticeText);

        sendTestNoticeButton = BotonesNuevos.Crear("Enviar aviso de prueba");
        sendTestNoticeButton.Name = "enviarAvisoPrueba";
        sendTestNoticeButton.Click += async (_, _) => await EnviarAvisoPruebaAsync();

        AgregarTitulo("Principal", primero: true);

        AgregarFila("Proveedor", primaryProvider);

        AgregarBloque("URL base", primaryBaseUrl);

        primaryResultLabel = CrearResultado("principalResultado", columna);
        var primaryOnlyFree = CreateOnlyFreeCheck("principalSoloGratis");
        primaryLoadModels = BotonesNuevos.Crear("Cargar modelos");
        primaryLoadModels.Name = "principalCargarModelos";
        AgregarModelo(primaryModel, primaryLoadModels, primaryOnlyFree);

        AgregarFila("Razonamiento", primaryReasoning);

        AgregarBloque("Clave API", primaryApiKey);
        primaryKeyNotice = CrearAvisoClave("principalAvisoClave", columna);
        AgregarSuelto(primaryKeyNotice, 4);

        primaryTestButton = BotonesNuevos.Crear("Probar");
        primaryTestButton.Name = "principalProbar";
        primaryLoadModels.Click += async (_, _) => await CargarModelosAsync(
            primaryKeys, primaryBaseUrl, primaryApiKey, primaryModel,
            primaryLoadModels, primaryOnlyFree, primaryKeyNotice, primaryResultLabel);
        primaryTestButton.Click += async (_, _) => await ProbarAsync(
            primaryKeys, primaryBaseUrl, primaryModel, primaryApiKey, primaryReasoning,
            primaryTestButton, primaryKeyNotice, primaryResultLabel);
        AgregarSuelto(primaryTestButton, 4);
        AgregarSuelto(CrearEnlaceGoogleAiStudio(), 4);
        AgregarSuelto(primaryResultLabel, 8);

        AgregarTitulo("Respaldo");

        AgregarFila("Proveedor", fallbackProvider);

        AgregarBloque("URL base", fallbackBaseUrl);

        fallbackResultLabel = CrearResultado("respaldoResultado", columna);
        var fallbackOnlyFree = CreateOnlyFreeCheck("respaldoSoloGratis");
        fallbackLoadModels = BotonesNuevos.Crear("Cargar modelos");
        fallbackLoadModels.Name = "respaldoCargarModelos";
        AgregarModelo(fallbackModel, fallbackLoadModels, fallbackOnlyFree);

        AgregarFila("Razonamiento", fallbackReasoning);

        AgregarBloque("Clave API", fallbackApiKey);
        fallbackKeyNotice = CrearAvisoClave("respaldoAvisoClave", columna);
        AgregarSuelto(fallbackKeyNotice, 4);

        fallbackTestButton = BotonesNuevos.Crear("Probar");
        fallbackTestButton.Name = "respaldoProbar";
        fallbackLoadModels.Click += async (_, _) => await CargarModelosAsync(
            fallbackKeys, fallbackBaseUrl, fallbackApiKey, fallbackModel,
            fallbackLoadModels, fallbackOnlyFree, fallbackKeyNotice, fallbackResultLabel);
        fallbackTestButton.Click += async (_, _) => await ProbarAsync(
            fallbackKeys, fallbackBaseUrl, fallbackModel, fallbackApiKey, fallbackReasoning,
            fallbackTestButton, fallbackKeyNotice, fallbackResultLabel);
        primaryBaseUrl.Leave += (_, _) => SincronizarClavePorUrl(
            primaryKeys, primaryBaseUrl, primaryApiKey, primaryKeyNotice, mostrarAviso: true);
        fallbackBaseUrl.Leave += (_, _) => SincronizarClavePorUrl(
            fallbackKeys, fallbackBaseUrl, fallbackApiKey, fallbackKeyNotice, mostrarAviso: true);
        primaryBaseUrl.TextChanged += (_, _) =>
        {
            ActualizarProveedorPorUrl(principal: true);
            LimpiarResultado(primaryResultLabel);
        };
        fallbackBaseUrl.TextChanged += (_, _) =>
        {
            ActualizarProveedorPorUrl(principal: false);
            LimpiarResultado(fallbackResultLabel);
        };
        primaryApiKey.TextChanged += (_, _) => LimpiarAvisoAlEscribirClave(
            primaryKeys, primaryApiKey, primaryKeyNotice);
        fallbackApiKey.TextChanged += (_, _) => LimpiarAvisoAlEscribirClave(
            fallbackKeys, fallbackApiKey, fallbackKeyNotice);
        primaryProvider.SelectionChangeCommitted += (_, _) => AplicarPresetSeleccionado(principal: true);
        fallbackProvider.SelectionChangeCommitted += (_, _) => AplicarPresetSeleccionado(principal: false);
        AgregarSuelto(fallbackTestButton, 4);
        AgregarSuelto(fallbackResultLabel, 8);

        AgregarTitulo("Disparador y modo de respuesta");

        AgregarFila("Comando para hablar con la IA", triggerCommand);
        AgregarAyuda("Tiene que empezar con ! (ejemplo: !bot). Si queda vacío o inválido se usa !ia.");

        AgregarFila("Modo de respuesta", responseMode);
        AgregarAyuda("En 'Todo el chat' el bot responde a cualquier mensaje; el límite global sigue aplicando.");

        AgregarFila("Mínimo de caracteres (solo Todo el chat)", minMessageLength);
        AgregarAyuda("0 = apagado.");

        AgregarFila("Intervalo mínimo entre respuestas, en segundos (solo Todo el chat)", minIntervalSeconds);
        AgregarAyuda("0 = apagado.");

        AgregarFila("Cooldown por usuario de IA (segundos)", cooldownIaUsuario);
        AgregarAyuda("0 = sin cooldown. Se aplica a las respuestas de IA del chat.");

        AgregarTitulo("Ajustes del modelo");

        AgregarFila("Temperatura (creatividad)", temperature);
        AgregarAyuda("0.0 a 2.0.");

        AgregarFila("Largo máximo de respuesta (tokens)", maxTokens);
        temperature.Height = maxTokens.Height;
        AgregarAyuda("20 a 1000. Si es muy bajo, la respuesta puede salir vacía.");

        AgregarTitulo("Límites y frase de error");

        AgregarBloque("Frase cuando falla la IA (vacía = silencio)", errorPhrase);
        AgregarAyuda("Máximo 200 caracteres.");

        AgregarFila("Máximo de respuestas por minuto", maxPerMinute);
        AgregarAyuda("0 = sin tope.");

        AgregarFila("Máximo de respuestas por día", maxPerDay);
        AgregarAyuda("0 = sin tope.");

        AgregarFila("Máximo de respuestas por usuario por día", maxPerUserPerDay);
        AgregarAyuda("0 = sin tope.");

        AgregarTitulo("Avisos en el chat");

        AgregarSuelto(chatNoticesEnabled, 2);
        AgregarAyuda("Los avisos salen como mensajes de la cuenta de Twitch vinculada.");
        AgregarAyuda("Si los avisos no salen, volvé a conectar Twitch.");

        AgregarBloque("Texto de aviso de cooldown (vacío = no se envía)", cooldownNoticeText);
        AgregarAyuda("Variables: {usuario} y {segundos}.");

        AgregarBloque("Texto de aviso de tope diario (vacío = no se envía)", dailyLimitNoticeText);

        AgregarSuelto(forgetNoticeEnabled, 2);

        AgregarBloque("Texto de aviso de !olvidame (vacío = no se envía)", forgetNoticeText);

        AgregarSuelto(sendTestNoticeButton, 8);

        var saveButton = BotonesNuevos.Crear("Guardar");
        saveButton.Name = "guardarIa";
        saveButton.Margin = Padding.Empty;
        saveButton.Anchor = AnchorStyles.Left;
        saveButton.Click += (_, _) => Guardar();

        saveStatus.Name = "estadoIa";
        saveStatus.AutoSize = false;
        saveStatus.Dock = DockStyle.Fill;
        saveStatus.Height = Escalar(40);
        saveStatus.AutoEllipsis = true;
        saveStatus.TextAlign = ContentAlignment.MiddleLeft;
        saveStatus.ForeColor = UiColors.Muted;
        saveStatus.BackColor = Color.Transparent;
        saveStatus.Margin = new Padding(Escalar(10), 0, 0, 0);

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
        saveRow.Controls.Add(saveStatus, 1, 0);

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
        CapturarEstadoGuardado();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref cancellationDisposed, 1) == 0)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            cancellation.Dispose();
        }

        base.Dispose(disposing);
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

    private Label CrearResultado(string name, ColumnaAjustes columna)
    {
        var label = new Label
        {
            Name = name,
            AutoSize = false,
            Height = 0,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiColors.Muted,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Escalar(8))
        };
        label.TextChanged += (_, _) =>
        {
            label.Height = string.IsNullOrEmpty(label.Text) ? 0 : Escalar(40);
            columna.Recalcular();
        };
        return label;
    }

    private Label CrearAvisoClave(string name, ColumnaAjustes columna)
    {
        var label = new Label
        {
            Name = name,
            Text = "",
            AutoSize = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = false,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiColors.Warning,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Escalar(4))
        };
        label.TextChanged += (_, _) => columna.Recalcular();
        return label;
    }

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

    private void ConfigurarDecimal(
        NumericUpDown input,
        decimal minimo,
        decimal maximo,
        decimal valor,
        int decimales,
        decimal incremento)
    {
        input.Minimum = minimo;
        input.Maximum = maximo;
        input.DecimalPlaces = decimales;
        input.Increment = incremento;
        input.Value = Math.Round(
            Math.Clamp(valor, minimo, maximo),
            decimales,
            MidpointRounding.AwayFromZero);
        input.Width = Escalar(110);
        input.Anchor = AnchorStyles.Right;
        input.BackColor = UiColors.Input;
        input.ForeColor = UiColors.Text;
        input.BorderStyle = BorderStyle.FixedSingle;
        input.TextAlign = HorizontalAlignment.Center;
        input.Margin = Padding.Empty;
        TemaNumeros.Aplicar(input);
    }

    private void ConfigurarCheck(
        CheckBox checkBox,
        string name,
        string text,
        bool value)
    {
        checkBox.Name = name;
        checkBox.Text = text;
        checkBox.Checked = value;
        checkBox.AutoSize = true;
        checkBox.ForeColor = UiColors.Text;
        checkBox.BackColor = Color.Transparent;
        checkBox.Margin = new Padding(0, Escalar(4), 0, Escalar(8));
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

    private void ConfigurarComboModelo(ComboBox combo)
    {
        combo.DropDownStyle = ComboBoxStyle.DropDown;
        combo.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        combo.BackColor = UiColors.Input;
        combo.ForeColor = UiColors.Text;
        combo.FlatStyle = FlatStyle.Flat;
        combo.ItemHeight = Escalar(24);
        combo.Height = Escalar(32);
        combo.Margin = Padding.Empty;
    }

    private void ConfigurarComboRazonamiento(ComboBox combo)
    {
        ConfigurarComboModelo(combo);
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
    }

    private CheckBox CreateOnlyFreeCheck(string name) => new()
    {
        Name = name,
        Text = "Solo gratis probables",
        Checked = true,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        TextAlign = ContentAlignment.MiddleLeft,
        BackColor = UiColors.Background,
        ForeColor = UiColors.Text,
        Margin = Padding.Empty
    };

    private static void PopulateReasoningCombo(ComboBox combo, string value)
    {
        combo.Items.Clear();
        combo.Items.Add(DefaultReasoningLabel);
        foreach (var option in AiReasoningOptions)
            combo.Items.Add(option);

        var index = Array.IndexOf(AiReasoningOptions, value);
        combo.SelectedIndex = index >= 0 ? index + 1 : 0;
    }

    private static void PoblarComboProveedores(ComboBox combo)
    {
        combo.Items.Clear();
        foreach (var opcion in ProveedoresIaPresets.Opciones)
            combo.Items.Add(opcion.Nombre);
    }

    private static string SeleccionarProveedorPorUrl(ComboBox combo, string? baseUrl)
    {
        var preset = ProveedoresIaPresets.BuscarPorBaseUrl(baseUrl);
        var id = preset?.Id ?? ProveedoresIaPresets.IdPersonalizado;
        for (var i = 0; i < ProveedoresIaPresets.Opciones.Count; i++)
        {
            if (string.Equals(ProveedoresIaPresets.Opciones[i].Id, id, StringComparison.Ordinal))
            {
                if (combo.SelectedIndex != i)
                    combo.SelectedIndex = i;
                break;
            }
        }
        return id;
    }

    private void ActualizarProveedorPorUrl(bool principal)
    {
        if (principal)
            primaryProviderId = SeleccionarProveedorPorUrl(primaryProvider, primaryBaseUrl.Text);
        else
            fallbackProviderId = SeleccionarProveedorPorUrl(fallbackProvider, fallbackBaseUrl.Text);
    }

    private void LimpiarResultado(Label resultLabel)
    {
        if (IsDisposed || Disposing || resultLabel.IsDisposed)
            return;
        if (Volatile.Read(ref operacionEnCurso) != 0)
            return;
        if (resultLabel.Text.Length > 0)
            resultLabel.Text = "";
    }

    private void AplicarPresetSeleccionado(bool principal)
    {
        var proveedor = principal ? primaryProvider : fallbackProvider;
        var idAnterior = principal ? primaryProviderId : fallbackProviderId;
        var indice = proveedor.SelectedIndex;
        if (indice < 0 || indice >= ProveedoresIaPresets.Opciones.Count)
            return;

        var opcion = ProveedoresIaPresets.Opciones[indice];
        if (string.Equals(opcion.Id, idAnterior, StringComparison.Ordinal))
            return;

        if (principal)
            primaryProviderId = opcion.Id;
        else
            fallbackProviderId = opcion.Id;

        if (string.Equals(opcion.Id, ProveedoresIaPresets.IdPersonalizado, StringComparison.Ordinal))
            return;

        var baseUrl = principal ? primaryBaseUrl : fallbackBaseUrl;
        var modelo = principal ? primaryModel : fallbackModel;
        baseUrl.Text = opcion.BaseUrl;
        modelo.Text = opcion.Modelo;

        if (principal)
        {
            SincronizarClavePorUrl(
                primaryKeys, primaryBaseUrl, primaryApiKey, primaryKeyNotice, mostrarAviso: true);
        }
        else
        {
            SincronizarClavePorUrl(
                fallbackKeys, fallbackBaseUrl, fallbackApiKey, fallbackKeyNotice, mostrarAviso: true);
        }
    }

    private static string GetReasoningValue(ComboBox combo)
    {
        var text = combo.Text;
        return Array.IndexOf(AiReasoningOptions, text) >= 0 ? text : "";
    }

    private LinkLabel CrearEnlaceGoogleAiStudio()
    {
        var link = new LinkLabel
        {
            Name = "principalLinkGoogle",
            Text = "¿No tenés clave? Conseguila gratis en Google AI Studio",
            AutoSize = true,
            LinkColor = UiColors.Accent,
            ActiveLinkColor = UiColors.AccentHover,
            VisitedLinkColor = UiColors.Accent,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(4))
        };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(GoogleAiStudioKeyUrl)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                MessageBox.Show(
                    this,
                    $"No se pudo abrir el navegador. Copiá la dirección a mano:\n{GoogleAiStudioKeyUrl}",
                    "Abrir enlace",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        };
        return link;
    }

    private void EstablecerBotonesHabilitados(bool habilitados)
    {
        if (IsDisposed || Disposing)
            return;

        if (!primaryLoadModels.IsDisposed)
            primaryLoadModels.Enabled = habilitados;
        if (!primaryTestButton.IsDisposed)
            primaryTestButton.Enabled = habilitados;
        if (!fallbackLoadModels.IsDisposed)
            fallbackLoadModels.Enabled = habilitados;
        if (!fallbackTestButton.IsDisposed)
            fallbackTestButton.Enabled = habilitados;
    }

    public bool HayCambios =>
        !string.Equals(NormalizarTexto(primaryBaseUrl.Text), primaryBaseUrlGuardada, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(primaryModel.Text), primaryModelGuardado, StringComparison.Ordinal) ||
        !string.Equals(GetReasoningValue(primaryReasoning), primaryReasoningGuardado, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(fallbackBaseUrl.Text), fallbackBaseUrlGuardada, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(fallbackModel.Text), fallbackModelGuardado, StringComparison.Ordinal) ||
        !string.Equals(GetReasoningValue(fallbackReasoning), fallbackReasoningGuardado, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(primaryApiKey.Text), primaryApiKeyGuardada, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(fallbackApiKey.Text), fallbackApiKeyGuardada, StringComparison.Ordinal) ||
        !MapasIguales(primaryKeys.Mapa, primaryKeys.MapaGuardado) ||
        !MapasIguales(fallbackKeys.Mapa, fallbackKeys.MapaGuardado) ||
        !string.Equals(ObtenerTrigger(), triggerGuardado, StringComparison.Ordinal) ||
        ObtenerResponseMode() != responseModeGuardado ||
        NormalizarEntero(minMessageLength.Value, 0, 50) != minMessageLengthGuardado ||
        NormalizarEntero(minIntervalSeconds.Value, 0, 600) != minIntervalSecondsGuardado ||
        NormalizarEntero(cooldownIaUsuario.Value, 0, 3600) != cooldownIaGuardado ||
        !string.Equals(NormalizarTexto(errorPhrase.Text), errorPhraseGuardada, StringComparison.Ordinal) ||
        NormalizarEntero(maxPerMinute.Value, 0, 120) != maxPerMinuteGuardado ||
        NormalizarEntero(maxPerDay.Value, 0, 100000) != maxPerDayGuardado ||
        NormalizarEntero(maxPerUserPerDay.Value, 0, 100000) != maxPerUserPerDayGuardado ||
        ObtenerTemperatura() != temperatureGuardada ||
        NormalizarEntero(maxTokens.Value, 20, 1000) != maxTokensGuardado ||
        chatNoticesEnabled.Checked != chatNoticesEnabledGuardado ||
        !string.Equals(NormalizarTexto(cooldownNoticeText.Text), cooldownNoticeTextGuardado, StringComparison.Ordinal) ||
        !string.Equals(NormalizarTexto(dailyLimitNoticeText.Text), dailyLimitNoticeTextGuardado, StringComparison.Ordinal) ||
        forgetNoticeEnabled.Checked != forgetNoticeEnabledGuardado ||
        !string.Equals(NormalizarTexto(forgetNoticeText.Text), forgetNoticeTextGuardado, StringComparison.Ordinal);

    public bool GuardarCambios() => Guardar();

    public void DescartarCambios()
    {
        primaryBaseUrl.Text = primaryBaseUrlGuardada;
        primaryModel.Text = primaryModelGuardado;
        PopulateReasoningCombo(primaryReasoning, primaryReasoningGuardado);
        primaryApiKey.Text = primaryApiKeyGuardada;
        RestaurarClavesSeccion(primaryKeys, primaryBaseUrlGuardada, primaryKeyNotice);
        ActualizarProveedorPorUrl(principal: true);
        fallbackBaseUrl.Text = fallbackBaseUrlGuardada;
        fallbackModel.Text = fallbackModelGuardado;
        PopulateReasoningCombo(fallbackReasoning, fallbackReasoningGuardado);
        fallbackApiKey.Text = fallbackApiKeyGuardada;
        RestaurarClavesSeccion(fallbackKeys, fallbackBaseUrlGuardada, fallbackKeyNotice);
        ActualizarProveedorPorUrl(principal: false);
        triggerCommand.Text = triggerGuardado;
        responseMode.SelectedIndex = responseModeGuardado == AiResponseMode.AllChat ? 1 : 0;
        minMessageLength.Value = Math.Clamp(minMessageLengthGuardado, 0, 50);
        minIntervalSeconds.Value = Math.Clamp(minIntervalSecondsGuardado, 0, 600);
        cooldownIaUsuario.Value = Math.Clamp(cooldownIaGuardado, 0, 3600);
        errorPhrase.Text = errorPhraseGuardada;
        maxPerMinute.Value = Math.Clamp(maxPerMinuteGuardado, 0, 120);
        maxPerDay.Value = Math.Clamp(maxPerDayGuardado, 0, 100000);
        maxPerUserPerDay.Value = Math.Clamp(maxPerUserPerDayGuardado, 0, 100000);
        temperatureValida = TemperaturaIa.Normalizar(temperatureGuardada);
        temperature.Text = TemperaturaIa.Formatear(temperatureValida);
        maxTokens.Value = Math.Clamp(maxTokensGuardado, 20, 1000);
        chatNoticesEnabled.Checked = chatNoticesEnabledGuardado;
        cooldownNoticeText.Text = cooldownNoticeTextGuardado;
        dailyLimitNoticeText.Text = dailyLimitNoticeTextGuardado;
        forgetNoticeEnabled.Checked = forgetNoticeEnabledGuardado;
        forgetNoticeText.Text = forgetNoticeTextGuardado;
        LimpiarResultado(primaryResultLabel);
        LimpiarResultado(fallbackResultLabel);
        saveStatus.Text = "";
        saveStatus.ForeColor = UiColors.Muted;
    }

    private static string NormalizarTexto(string? texto) => (texto ?? "").Trim();

    private static Dictionary<string, string> CopiarMapa(Dictionary<string, string>? mapa)
    {
        var copia = new Dictionary<string, string>(StringComparer.Ordinal);
        if (mapa is not null)
        {
            foreach (var par in mapa)
            {
                if (string.IsNullOrEmpty(par.Key))
                    continue;
                copia[par.Key] = par.Value ?? "";
            }
        }
        return copia;
    }

    private static bool MapasIguales(
        Dictionary<string, string> actual,
        Dictionary<string, string> guardado)
    {
        var mapaActual = MapaSinVacios(actual);
        var mapaGuardado = MapaSinVacios(guardado);
        if (mapaActual.Count != mapaGuardado.Count)
            return false;

        foreach (var par in mapaActual)
        {
            if (!mapaGuardado.TryGetValue(par.Key, out var valor) ||
                !string.Equals(par.Value, valor, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static Dictionary<string, string> MapaSinVacios(Dictionary<string, string> mapa)
    {
        var resultado = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var par in mapa)
        {
            var valor = NormalizarTexto(par.Value);
            if (valor.Length > 0)
                resultado[par.Key] = valor;
        }
        return resultado;
    }

    private static void InicializarClavesSeccion(
        EstadoClavesIa estado,
        Dictionary<string, string>? mapaSecreto,
        string urlConfig,
        string claveGuardada,
        CampoTexto apiKeyInput)
    {
        estado.Mapa = CopiarMapa(mapaSecreto);
        var url = ProveedoresIaPresets.NormalizarBaseUrl(urlConfig) ?? "";
        var clave = NormalizarTexto(claveGuardada);
        if (url.Length > 0)
        {
            if (clave.Length > 0)
            {
                estado.Mapa[url] = clave;
                apiKeyInput.Text = clave;
            }
            else
            {
                estado.Mapa[url] = "";
                apiKeyInput.Text = "";
            }
        }
        else
        {
            apiKeyInput.Text = clave;
        }
        estado.PropietarioUrl = url;
    }

    private static void SincronizarClavePorUrl(
        EstadoClavesIa estado,
        CampoTexto baseUrlInput,
        CampoTexto apiKeyInput,
        Label avisoLabel,
        bool mostrarAviso)
    {
        var nuevaUrl = ProveedoresIaPresets.NormalizarBaseUrl(baseUrlInput.Text) ?? "";
        if (string.Equals(nuevaUrl, estado.PropietarioUrl, StringComparison.Ordinal))
            return;

        var urlAnterior = estado.PropietarioUrl;
        var claveActual = NormalizarTexto(apiKeyInput.Text);

        var claveAnteriorEnMapa = "";
        if (urlAnterior.Length > 0 &&
            estado.Mapa.TryGetValue(urlAnterior, out var anterior))
            claveAnteriorEnMapa = NormalizarTexto(anterior);

        var claveNueva = "";
        if (nuevaUrl.Length > 0 &&
            estado.Mapa.TryGetValue(nuevaUrl, out var existente))
            claveNueva = NormalizarTexto(existente);

        var claveSinGuardar = urlAnterior.Length > 0 &&
            claveActual.Length > 0 &&
            !string.Equals(claveActual, claveAnteriorEnMapa, StringComparison.Ordinal);

        var conservarEscrito = urlAnterior.Length == 0 && claveNueva.Length == 0;
        if (!conservarEscrito)
        {
            estado.Sincronizando = true;
            try
            {
                apiKeyInput.Text = claveNueva;
            }
            finally
            {
                estado.Sincronizando = false;
            }
        }
        estado.PropietarioUrl = nuevaUrl;

        if (!mostrarAviso)
            return;

        LimpiarAvisoClave(estado, avisoLabel);
        if (claveSinGuardar)
        {
            const string mensaje =
                "La clave sin guardar no se asoció a ningún proveedor. Pegala de nuevo para esta URL.";
            estado.AvisoTexto = mensaje;
            avisoLabel.Text = mensaje;
            return;
        }

        if (urlAnterior.Length > 0 &&
            claveAnteriorEnMapa.Length > 0 &&
            nuevaUrl.Length > 0 &&
            claveNueva.Length == 0)
        {
            var nombreProveedor = NombreProveedorUrl(urlAnterior);
            var mensaje =
                "La clave anterior quedó guardada para " + nombreProveedor +
                "; este proveedor todavía no tiene clave.";
            estado.AvisoTexto = mensaje;
            avisoLabel.Text = mensaje;
        }
    }

    private static void LimpiarAvisoAlEscribirClave(
        EstadoClavesIa estado,
        CampoTexto apiKeyInput,
        Label avisoLabel)
    {
        if (estado.Sincronizando)
            return;
        if (NormalizarTexto(apiKeyInput.Text).Length == 0)
            return;
        LimpiarAvisoClave(estado, avisoLabel);
    }

    private static void LimpiarAvisoClave(EstadoClavesIa estado, Label avisoLabel)
    {
        if (estado.AvisoTexto.Length > 0 &&
            string.Equals(avisoLabel.Text, estado.AvisoTexto, StringComparison.Ordinal))
            avisoLabel.Text = "";
        estado.AvisoTexto = "";
    }

    private static void RestaurarClavesSeccion(
        EstadoClavesIa estado,
        string urlGuardada,
        Label avisoLabel)
    {
        estado.Mapa = CopiarMapa(estado.MapaGuardado);
        estado.PropietarioUrl = ProveedoresIaPresets.NormalizarBaseUrl(urlGuardada) ?? "";
        estado.Sincronizando = false;
        LimpiarAvisoClave(estado, avisoLabel);
    }

    private static string NombreProveedorUrl(string urlNormalizada)
    {
        var preset = ProveedoresIaPresets.BuscarPorBaseUrl(urlNormalizada);
        if (preset is not null)
            return preset.Nombre;

        if (Uri.TryCreate(urlNormalizada, UriKind.Absolute, out var uri) &&
            !string.IsNullOrEmpty(uri.Host))
            return uri.Host;

        return "la URL anterior";
    }

    private static int NormalizarEntero(decimal valor, int minimo, int maximo) =>
        Math.Clamp((int)valor, minimo, maximo);

    private decimal ObtenerTemperatura() =>
        TemperaturaIa.TryParse(temperature.Text, out var valor) ? valor : temperatureValida;

    private void NormalizarCampoTemperatura()
    {
        var valor = ObtenerTemperatura();
        temperatureValida = valor;
        var texto = TemperaturaIa.Formatear(valor);
        if (!string.Equals(temperature.Text, texto, StringComparison.Ordinal))
            temperature.Text = texto;
    }

    private string ObtenerTrigger() => AiTriggerValidator.Normalize(triggerCommand.Text);

    private AiResponseMode ObtenerResponseMode() => responseMode.SelectedIndex == 1
        ? AiResponseMode.AllChat
        : AiResponseMode.CommandOnly;

    private void CapturarEstadoGuardado()
    {
        primaryBaseUrlGuardada = NormalizarTexto(primaryBaseUrl.Text);
        primaryModelGuardado = NormalizarTexto(primaryModel.Text);
        primaryReasoningGuardado = GetReasoningValue(primaryReasoning);
        fallbackBaseUrlGuardada = NormalizarTexto(fallbackBaseUrl.Text);
        fallbackModelGuardado = NormalizarTexto(fallbackModel.Text);
        fallbackReasoningGuardado = GetReasoningValue(fallbackReasoning);
        primaryApiKeyGuardada = NormalizarTexto(primaryApiKey.Text);
        fallbackApiKeyGuardada = NormalizarTexto(fallbackApiKey.Text);
        primaryKeys.MapaGuardado = CopiarMapa(primaryKeys.Mapa);
        fallbackKeys.MapaGuardado = CopiarMapa(fallbackKeys.Mapa);
        triggerGuardado = ObtenerTrigger();
        responseModeGuardado = ObtenerResponseMode();
        minMessageLengthGuardado = NormalizarEntero(minMessageLength.Value, 0, 50);
        minIntervalSecondsGuardado = NormalizarEntero(minIntervalSeconds.Value, 0, 600);
        cooldownIaGuardado = NormalizarEntero(cooldownIaUsuario.Value, 0, 3600);
        errorPhraseGuardada = NormalizarTexto(errorPhrase.Text);
        maxPerMinuteGuardado = NormalizarEntero(maxPerMinute.Value, 0, 120);
        maxPerDayGuardado = NormalizarEntero(maxPerDay.Value, 0, 100000);
        maxPerUserPerDayGuardado = NormalizarEntero(maxPerUserPerDay.Value, 0, 100000);
        temperatureGuardada = ObtenerTemperatura();
        maxTokensGuardado = NormalizarEntero(maxTokens.Value, 20, 1000);
        chatNoticesEnabledGuardado = chatNoticesEnabled.Checked;
        cooldownNoticeTextGuardado = NormalizarTexto(cooldownNoticeText.Text);
        dailyLimitNoticeTextGuardado = NormalizarTexto(dailyLimitNoticeText.Text);
        forgetNoticeEnabledGuardado = forgetNoticeEnabled.Checked;
        forgetNoticeTextGuardado = NormalizarTexto(forgetNoticeText.Text);
    }

    private bool Guardar()
    {
        SincronizarClavePorUrl(
            primaryKeys, primaryBaseUrl, primaryApiKey, primaryKeyNotice, mostrarAviso: true);
        SincronizarClavePorUrl(
            fallbackKeys, fallbackBaseUrl, fallbackApiKey, fallbackKeyNotice, mostrarAviso: true);

        var primaryBaseUrlAnterior = config.AiPrimaryBaseUrl;
        var primaryModelAnterior = config.AiPrimaryModel;
        var primaryReasoningAnterior = config.AiPrimaryReasoningEffort;
        var fallbackBaseUrlAnterior = config.AiFallbackBaseUrl;
        var fallbackModelAnterior = config.AiFallbackModel;
        var fallbackReasoningAnterior = config.AiFallbackReasoningEffort;
        var primaryKeyAnterior = secret.AiPrimaryApiKey;
        var fallbackKeyAnterior = secret.AiFallbackApiKey;
        var primaryProviderKeysAnterior = CopiarMapa(secret.AiPrimaryProviderKeys);
        var fallbackProviderKeysAnterior = CopiarMapa(secret.AiFallbackProviderKeys);
        var triggerAnterior = config.AiTrigger;
        var responseModeAnterior = config.AiResponseMode;
        var minMessageLengthAnterior = config.AiMinMessageLength;
        var minIntervalSecondsAnterior = config.AiMinIntervalSeconds;
        var cooldownIaAnterior = config.CooldownSeconds;
        var errorPhraseAnterior = config.AiErrorPhrase;
        var maxPerMinuteAnterior = config.AiMaxPerMinute;
        var maxPerDayAnterior = config.AiMaxPerDay;
        var maxPerUserPerDayAnterior = config.AiMaxPerUserPerDay;
        var temperatureAnterior = config.AiTemperature;
        var maxTokensAnterior = config.AiMaxTokens;
        var chatNoticesEnabledAnterior = config.AiChatNoticesEnabled;
        var cooldownNoticeTextAnterior = config.AiCooldownNoticeText;
        var dailyLimitNoticeTextAnterior = config.AiDailyLimitNoticeText;
        var forgetNoticeEnabledAnterior = config.AiForgetNoticeEnabled;
        var forgetNoticeTextAnterior = config.AiForgetNoticeText;

        var temperaturaActual = ObtenerTemperatura();
        var fraseError = NormalizarTexto(errorPhrase.Text);
        if (fraseError.Length > 200)
        {
            saveStatus.Text = "La frase de error no puede superar los 200 caracteres.";
            saveStatus.ForeColor = UiColors.Error;
            return false;
        }

        var primaryBaseUrlActual = NormalizarTexto(primaryBaseUrl.Text);
        var fallbackBaseUrlActual = NormalizarTexto(fallbackBaseUrl.Text);
        config.AiPrimaryBaseUrl = primaryBaseUrlActual;
        config.AiPrimaryModel = NormalizarTexto(primaryModel.Text);
        config.AiPrimaryReasoningEffort = GetReasoningValue(primaryReasoning);
        config.AiFallbackBaseUrl = fallbackBaseUrlActual;
        config.AiFallbackModel = NormalizarTexto(fallbackModel.Text);
        config.AiFallbackReasoningEffort = GetReasoningValue(fallbackReasoning);
        var primaryApiKeyActual = NormalizarTexto(primaryApiKey.Text);
        var fallbackApiKeyActual = NormalizarTexto(fallbackApiKey.Text);
        var primaryUrlNormalizada = ProveedoresIaPresets.NormalizarBaseUrl(primaryBaseUrlActual) ?? "";
        if (primaryUrlNormalizada.Length > 0)
            primaryKeys.Mapa[primaryUrlNormalizada] = primaryApiKeyActual;
        primaryKeys.PropietarioUrl = primaryUrlNormalizada;
        var fallbackUrlNormalizada = ProveedoresIaPresets.NormalizarBaseUrl(fallbackBaseUrlActual) ?? "";
        if (fallbackUrlNormalizada.Length > 0)
            fallbackKeys.Mapa[fallbackUrlNormalizada] = fallbackApiKeyActual;
        fallbackKeys.PropietarioUrl = fallbackUrlNormalizada;
        secret.AiPrimaryApiKey = primaryApiKeyActual;
        secret.AiFallbackApiKey = fallbackApiKeyActual;
        secret.AiPrimaryProviderKeys = CopiarMapa(primaryKeys.Mapa);
        secret.AiFallbackProviderKeys = CopiarMapa(fallbackKeys.Mapa);

        var trigger = ObtenerTrigger();
        config.AiTrigger = trigger;
        config.AiResponseMode = ObtenerResponseMode();
        if (minMessageLength.Value is >= 0 and <= 50)
            config.AiMinMessageLength = (int)minMessageLength.Value;
        if (minIntervalSeconds.Value is >= 0 and <= 600)
            config.AiMinIntervalSeconds = (int)minIntervalSeconds.Value;
        config.CooldownSeconds = NormalizarEntero(cooldownIaUsuario.Value, 0, 3600);
        config.AiErrorPhrase = fraseError;
        config.AiMaxPerMinute = (int)maxPerMinute.Value;
        config.AiMaxPerDay = (int)maxPerDay.Value;
        config.AiMaxPerUserPerDay = (int)maxPerUserPerDay.Value;
        config.AiTemperature = (double)temperaturaActual;
        config.AiMaxTokens = (int)maxTokens.Value;
        config.AiChatNoticesEnabled = chatNoticesEnabled.Checked;
        config.AiCooldownNoticeText = NormalizarTexto(cooldownNoticeText.Text);
        config.AiDailyLimitNoticeText = NormalizarTexto(dailyLimitNoticeText.Text);
        config.AiForgetNoticeEnabled = forgetNoticeEnabled.Checked;
        config.AiForgetNoticeText = NormalizarTexto(forgetNoticeText.Text);

        var secretoGuardado = false;
        try
        {
            guardarSecret(secret);
            secretoGuardado = true;
            guardarConfig();
        }
        catch (Exception ex)
        {
            config.AiPrimaryBaseUrl = primaryBaseUrlAnterior;
            config.AiPrimaryModel = primaryModelAnterior;
            config.AiPrimaryReasoningEffort = primaryReasoningAnterior;
            config.AiFallbackBaseUrl = fallbackBaseUrlAnterior;
            config.AiFallbackModel = fallbackModelAnterior;
            config.AiFallbackReasoningEffort = fallbackReasoningAnterior;
            config.AiTrigger = triggerAnterior;
            config.AiResponseMode = responseModeAnterior;
            config.AiMinMessageLength = minMessageLengthAnterior;
            config.AiMinIntervalSeconds = minIntervalSecondsAnterior;
            config.CooldownSeconds = cooldownIaAnterior;
            config.AiErrorPhrase = errorPhraseAnterior;
            config.AiMaxPerMinute = maxPerMinuteAnterior;
            config.AiMaxPerDay = maxPerDayAnterior;
            config.AiMaxPerUserPerDay = maxPerUserPerDayAnterior;
            config.AiTemperature = temperatureAnterior;
            config.AiMaxTokens = maxTokensAnterior;
            config.AiChatNoticesEnabled = chatNoticesEnabledAnterior;
            config.AiCooldownNoticeText = cooldownNoticeTextAnterior;
            config.AiDailyLimitNoticeText = dailyLimitNoticeTextAnterior;
            config.AiForgetNoticeEnabled = forgetNoticeEnabledAnterior;
            config.AiForgetNoticeText = forgetNoticeTextAnterior;
            secret.AiPrimaryApiKey = primaryKeyAnterior;
            secret.AiFallbackApiKey = fallbackKeyAnterior;
            secret.AiPrimaryProviderKeys = primaryProviderKeysAnterior;
            secret.AiFallbackProviderKeys = fallbackProviderKeysAnterior;

            if (secretoGuardado)
            {
                try
                {
                    guardarSecret(secret);
                }
                catch (Exception rollbackEx)
                {
                    logger?.Log("IA_GUARDAR", rollbackEx.GetType().Name);
                }
            }

            logger?.Log("IA_GUARDAR", ex.GetType().Name);
            saveStatus.Text = "No se pudo guardar la configuración de IA.";
            saveStatus.ForeColor = UiColors.Error;
            return false;
        }

        triggerCommand.Text = trigger;
        errorPhrase.Text = fraseError;
        cooldownNoticeText.Text = config.AiCooldownNoticeText;
        dailyLimitNoticeText.Text = config.AiDailyLimitNoticeText;
        forgetNoticeText.Text = config.AiForgetNoticeText;
        cooldownIaUsuario.Value = Math.Clamp(config.CooldownSeconds, 0, 3600);
        temperatureValida = temperaturaActual;
        temperature.Text = TemperaturaIa.Formatear(temperaturaActual);
        CapturarEstadoGuardado();
        ActualizarProveedorPorUrl(principal: true);
        ActualizarProveedorPorUrl(principal: false);
        LimpiarResultado(primaryResultLabel);
        LimpiarResultado(fallbackResultLabel);
        LimpiarAvisoClave(primaryKeys, primaryKeyNotice);
        LimpiarAvisoClave(fallbackKeys, fallbackKeyNotice);
        try
        {
            alGuardar?.Invoke();
            saveStatus.Text = "Guardado";
            saveStatus.ForeColor = UiColors.Success;
        }
        catch (Exception ex)
        {
            logger?.Log("IA_GUARDAR", ex.GetType().Name);
            saveStatus.Text = "Guardado, pero no se pudo aplicar";
            saveStatus.ForeColor = UiColors.Warning;
        }
        return true;
    }

    private async Task EnviarAvisoPruebaAsync()
    {
        if (IsDisposed || Disposing)
            return;

        var notice = cooldownNoticeText.Text
            .Replace("{usuario}", "prueba")
            .Replace("{segundos}", "10");
        sendTestNoticeButton.Enabled = false;
        try
        {
            var enviar = enviarAviso;
            if (enviar is null)
            {
                saveStatus.Text = "No se pudo enviar el aviso. Revisá que Twitch esté conectado.";
                saveStatus.ForeColor = UiColors.Error;
                return;
            }

            var enviado = await Task.Run(() => enviar(notice));
            if (IsDisposed || Disposing)
                return;

            if (enviado)
            {
                saveStatus.Text = "Aviso enviado";
                saveStatus.ForeColor = UiColors.Success;
            }
            else
            {
                saveStatus.Text = "No se pudo enviar el aviso. Revisá que Twitch esté conectado.";
                saveStatus.ForeColor = UiColors.Error;
            }
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing)
            {
                saveStatus.Text = "No se pudo enviar el aviso. Revisá que Twitch esté conectado.";
                saveStatus.ForeColor = UiColors.Error;
            }
        }
        finally
        {
            if (!IsDisposed && !sendTestNoticeButton.IsDisposed)
                sendTestNoticeButton.Enabled = true;
        }
    }

    private async Task ProbarAsync(
        EstadoClavesIa claves,
        CampoTexto baseUrlInput,
        ComboBox modelInput,
        CampoTexto apiKeyInput,
        ComboBox reasoningInput,
        Button testButton,
        Label avisoClaveLabel,
        Label resultLabel)
    {
        if (IsDisposed || Disposing)
            return;
        if (Interlocked.CompareExchange(ref operacionEnCurso, 1, 0) != 0)
            return;

        try
        {
            SincronizarClavePorUrl(
                claves, baseUrlInput, apiKeyInput, avisoClaveLabel, mostrarAviso: true);
            var baseUrl = baseUrlInput.Text.Trim();
            var model = modelInput.Text.Trim();
            var apiKey = apiKeyInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(baseUrl) ||
                string.IsNullOrWhiteSpace(model) ||
                string.IsNullOrWhiteSpace(apiKey))
            {
                if (!IsDisposed && IsHandleCreated && !resultLabel.IsDisposed)
                    resultLabel.Text = "Falta completar URL, modelo y clave.";
                return;
            }

            EstablecerBotonesHabilitados(false);
            resultLabel.Text = "Probando...";

            var client = crearCliente(
                baseUrl, apiKey, model, GetReasoningValue(reasoningInput), logger);
            var stopwatch = Stopwatch.StartNew();
            var result = await client.CompleteAsync(
                new[] { new AiMessage("user", "Decime hola en una frase corta.") },
                cancellation.Token);
            stopwatch.Stop();

            if (IsDisposed || !IsHandleCreated || resultLabel.IsDisposed)
                return;

            var elapsed = stopwatch.Elapsed.TotalSeconds.ToString(
                "0.0", CultureInfo.InvariantCulture);
            if (result.Success)
            {
                var text = result.Text ?? "";
                if (text.Length > 200)
                    text = text[..200];
                resultLabel.Text = "OK (" + elapsed + " s): " + text;
            }
            else
            {
                var httpSuffix = result.HttpStatus.HasValue
                    ? " (HTTP " + result.HttpStatus.Value + ")"
                    : "";
                resultLabel.Text = "Falló: " + result.Error + httpSuffix + " (" + elapsed + " s)";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            if (!IsDisposed && IsHandleCreated && !resultLabel.IsDisposed)
                resultLabel.Text = "Falló: Other";
        }
        finally
        {
            Interlocked.Exchange(ref operacionEnCurso, 0);
            EstablecerBotonesHabilitados(true);
        }
    }

    private async Task CargarModelosAsync(
        EstadoClavesIa claves,
        CampoTexto baseUrlInput,
        CampoTexto apiKeyInput,
        ComboBox modelInput,
        Button loadButton,
        CheckBox onlyFreeCheck,
        Label avisoClaveLabel,
        Label resultLabel)
    {
        if (IsDisposed || Disposing)
            return;
        if (Interlocked.CompareExchange(ref operacionEnCurso, 1, 0) != 0)
            return;

        try
        {
            SincronizarClavePorUrl(
                claves, baseUrlInput, apiKeyInput, avisoClaveLabel, mostrarAviso: true);
            var baseUrl = baseUrlInput.Text.Trim();
            var apiKey = apiKeyInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey))
            {
                if (!IsDisposed && IsHandleCreated && !resultLabel.IsDisposed)
                    resultLabel.Text = "Falta completar URL y clave.";
                return;
            }

            EstablecerBotonesHabilitados(false);
            resultLabel.Text = "Cargando...";
            var result = await listarModelos(baseUrl, apiKey, cancellation.Token);

            if (IsDisposed || !IsHandleCreated ||
                modelInput.IsDisposed || onlyFreeCheck.IsDisposed || resultLabel.IsDisposed)
                return;

            if (result.Success)
            {
                var total = result.Models.Count;
                var filtered = onlyFreeCheck.Checked;
                var models = AiModelFilter.FilterModels(
                    result.Models, baseUrl, filtered);
                var current = modelInput.Text;

                modelInput.BeginUpdate();
                try
                {
                    modelInput.Items.Clear();
                    foreach (var id in models)
                        modelInput.Items.Add(id);
                }
                finally
                {
                    modelInput.EndUpdate();
                }
                modelInput.Text = current;

                if (models.Count == 0 && filtered)
                    resultLabel.Text = "Ninguno pasó el filtro: desmarcá 'Solo gratis probables'.";
                else if (filtered)
                    resultLabel.Text = models.Count + " de " + total + " modelos (filtrados)";
                else
                    resultLabel.Text = total + " modelos cargados";
            }
            else
            {
                resultLabel.Text = result.HttpStatus.HasValue
                    ? "Falló: " + result.Error + " (HTTP " + result.HttpStatus.Value + ")"
                    : "Falló: " + result.Error;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            if (!IsDisposed && IsHandleCreated && !resultLabel.IsDisposed)
                resultLabel.Text = "Falló: Other";
        }
        finally
        {
            Interlocked.Exchange(ref operacionEnCurso, 0);
            EstablecerBotonesHabilitados(true);
        }
    }
}
