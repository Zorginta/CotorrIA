using System.Diagnostics;
using System.Globalization;
using System.Text;
using TwitchTtsApp;
using TwitchTtsApp.Logging;
using TwitchTtsApp.Voice;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaVoz : UserControl, IPestanaConCambios
{
    private const string GroqKeysUrl = "https://console.groq.com/keys";
    private const string AwsSignupUrl = "https://signin.aws.amazon.com/signup?request_type=builderId";
    private const string AwsPollyPricingUrl = "https://aws.amazon.com/polly/pricing/";
    private const string AwsFreeTierUrl = "https://aws.amazon.com/free/free-tier-faqs/";
    private const string FishApiKeyUrl = "https://fish.audio/app/developers/get-started/";
    private const string FishPricingUrl = "https://docs.fish.audio/developer-guide/models-pricing/pricing-and-rate-limits/";
    private const string ElevenLabsApiKeyUrl = "https://elevenlabs.io/app/settings/api-keys";
    private const string ElevenLabsPricingUrl = "https://elevenlabs.io/pricing";
    private const string TtsMonsterConsoleUrl = "https://console.tts.monster";
    private const string TtsMonsterDocsUrl = "https://docs.tts.monster";

    private sealed record ProveedorOpcion(TtsProvider? Proveedor, string Nombre);
    private sealed record RegionOpcion(string Id, string Nombre);
    private sealed record VozPollyOpcion(string Id, string Nombre, string[] Motores);
    private sealed record RespaldoOpcion(TtsProvider Proveedor, string Nombre);

    private sealed class EstadoControlesVoz
    {
        public int Volumen;
        public int AntiguedadMaxima;
        public bool AudioHaySeleccion;
        public int AudioNumero;
        public string AudioNombre = "";
        public string AudioDisplay = "";
        public bool AudioDisponible;
        public bool MicrofonoHaySeleccion;
        public string Microfono = "";
        public string MicrofonoDisplay = "";
        public bool MicrofonoDisponible;
        public bool PttActivo;
        public string PttTecla = "";
        public bool AiSttEnabled;
        public bool AiVoiceToAiEnabled;
        public string AiSttBaseUrl = "";
        public string AiSttModel = "";
        public string AiSttLanguage = "";
        public string AiSttPrompt = "";
        public string AiSttApiKey = "";
        public int AiSttMaxAudioSeconds;
        public decimal AiSttSilenceThresholdDb;
        public int AiSttMinVoiceMs;
        public TtsProvider? Proveedor;
        public string AwsRegion = "";
        public string AwsVoz = "";
        public string AwsMotor = "";
        public string AwsAccessKeyId = "";
        public string AwsSecretAccessKey = "";
        public string WindowsVoz = "";
        public string FishClaveApi = "";
        public string FishVoz = "";
        public string FishModelo = "";
        public decimal FishVelocidad;
        public string ElevenLabsClaveApi = "";
        public string ElevenLabsVoz = "";
        public string ElevenLabsModelo = "";
        public decimal ElevenLabsEstabilidad;
        public decimal ElevenLabsSimilitud;
        public decimal ElevenLabsEstilo;
        public decimal ElevenLabsVelocidad;
        public bool ElevenLabsRefuerzo;
        public string TtsMonsterClaveApi = "";
        public string TtsMonsterVoz = "";
        public bool RespaldoActivo;
        public string RespaldoProveedores = "";
    }

    private static readonly RespaldoOpcion[] ProveedoresRespaldo =
    [
        new(TtsProvider.AmazonPolly, "Amazon Polly"),
        new(TtsProvider.Windows, "Windows (local)"),
        new(TtsProvider.FishAudio, "Fish Audio"),
        new(TtsProvider.ElevenLabs, "ElevenLabs"),
        new(TtsProvider.TtsMonster, "TTS.Monster")
    ];

    private static readonly RegionOpcion[] RegionesAws =
    [
        new("us-east-1", "EE. UU. Este — Virginia del Norte"),
        new("us-east-2", "EE. UU. Este — Ohio"),
        new("us-west-2", "EE. UU. Oeste — Oregón"),
        new("eu-west-1", "Europa — Irlanda"),
        new("eu-central-1", "Europa — Fráncfort"),
        new("eu-west-2", "Europa — Londres"),
        new("ap-southeast-1", "Asia Pacífico — Singapur"),
        new("ap-southeast-2", "Asia Pacífico — Sídney"),
        new("ap-northeast-1", "Asia Pacífico — Tokio")
    ];

    private static readonly VozPollyOpcion[] VocesPolly =
    [
        CrearVozPolly("Mia", "Mia", "es-MX", "standard", "neural", "generative"),
        CrearVozPolly("Andres", "Andrés", "es-US", "standard", "neural", "generative"),
        CrearVozPolly("Lupe", "Lupe", "es-US", "standard", "neural", "generative"),
        CrearVozPolly("Lucia", "Lucía", "es-ES", "standard", "neural"),
        CrearVozPolly("Sergio", "Sergio", "es-ES", "standard", "neural"),
        CrearVozPolly("Conchita", "Conchita", "es-ES", "standard"),
        CrearVozPolly("Enrique", "Enrique", "es-ES", "standard"),
        CrearVozPolly("Penelope", "Penélope", "es-US", "standard"),
        CrearVozPolly("Miguel", "Miguel", "es-US", "standard")
    ];

    private readonly AppConfig config;
    private readonly AppConfig.AwsSecret secret;
    private readonly AppLogger? logger;
    private readonly Action guardarConfig;
    private readonly Action<AppConfig.AwsSecret> guardarSecret;
    private readonly IVozOpcionesLoader cargadorOpciones;
    private readonly CancellationTokenSource cancellation = new();
    private readonly object cargasLock = new();
    private readonly List<CancellationTokenSource> cargasActivas = new();
    private readonly Dictionary<Button, int> generacionCargas = new();
    private readonly Dictionary<Button, CancellationTokenSource> ctsCargas = new();
    private readonly Dictionary<Button, (int Generacion, Label Estado)> estadosCargasActivas = new();
    private int secuenciaCarga;
    private bool vocesWindowsCargadas;
    private int cancellationDisposed;
    private readonly NumericUpDown volumen = new();
    private readonly NumericUpDown antiguedadMaxima = new();
    private readonly ThemedComboBox salidaAudio = new();
    private readonly Button actualizarSalidaAudio =
        BotonesNuevos.Crear("Actualizar dispositivos", 180);
    private readonly ThemedComboBox microfonoPtt = new();
    private readonly Button actualizarMicrofono =
        BotonesNuevos.Crear("Actualizar lista", 180);
    private readonly Func<IReadOnlyList<MicrophoneDeviceInfo>> listarMicrofonos;
    private readonly PushToTalkCoordinator pushToTalk;
    private readonly CheckBox pttActivo = new();
    private readonly Label pttTecla = new();
    private readonly Button pttElegirTecla = BotonesNuevos.Crear("Elegir tecla", 140);
    private readonly Label pttMensaje = new();
    private readonly Label pttEstado = new();
    private readonly CheckBox aiSttEnabled = new();
    private readonly CheckBox aiVoiceToAiEnabled = new();
    private readonly CampoTexto aiSttBaseUrl = new();
    private readonly CampoTexto aiSttModel = new();
    private readonly CampoTexto aiSttLanguage = new();
    private readonly CampoTexto aiSttPrompt = new();
    private readonly CampoTexto aiSttApiKey = new();
    private readonly CheckBox mostrarClaveGroq = new();
    private readonly Button probarStt = BotonesNuevos.Crear("Probar", 120);
    private readonly Label pruebaSttEstado = new();
    private readonly Label aiSttEstado = new();
    private readonly TextBox aiSttUltimoTexto = new();
    private readonly IVoiceToAiMonitor? voiceToAi;
    private readonly SttTestRunner pruebaSttRunner;
    private int pruebaSttGeneracion;
    private readonly NumericUpDown aiSttMaxAudioSeconds = new();
    private readonly NumericUpDown aiSttSilenceThresholdDb = new();
    private readonly NumericUpDown aiSttMinVoiceMs = new();
    private readonly Button guardar = BotonesNuevos.Crear("Guardar");
    private string teclaPttPendiente;
    private int capturaPttEnCurso;
    private int capturaPttGeneracion;
    private bool errorAplicacionPtt;
    private bool restaurandoControles;
    private readonly ThemedComboBox proveedorVoz = new();
    private readonly CampoTexto awsAccessKeyId = new();
    private readonly CampoTexto awsSecretAccessKey = new();
    private readonly CheckBox mostrarClavesAws = new();
    private readonly ThemedComboBox awsRegion = new();
    private readonly ThemedComboBox awsVoz = new();
    private readonly ThemedComboBox awsMotor = new();
    private readonly ThemedComboBox windowsVoz = new();
    private readonly Label windowsEstado = new();
    private readonly Button awsCargarVoces = BotonesNuevos.Crear("Cargar voces", 120);
    private readonly Label awsEstado = new();
    private readonly Button windowsCargarVoces = BotonesNuevos.Crear("Cargar voces", 120);
    private readonly Button fishCargarVoces = BotonesNuevos.Crear("Cargar voces", 120);
    private readonly Button fishCargarModelos = BotonesNuevos.Crear("Cargar modelos", 120);
    private readonly Label fishEstado = new();
    private readonly Button elevenLabsCargarVoces = BotonesNuevos.Crear("Cargar voces", 120);
    private readonly Button elevenLabsCargarModelos = BotonesNuevos.Crear("Cargar modelos", 120);
    private readonly Label elevenLabsEstado = new();
    private readonly Button ttsMonsterCargarVoces = BotonesNuevos.Crear("Cargar voces", 120);
    private readonly Label ttsMonsterEstado = new();
    private readonly CampoTexto fishClaveApi = new();
    private readonly CheckBox mostrarClaveFish = new();
    private readonly ThemedComboBox fishVoz = new();
    private readonly ThemedComboBox fishModelo = new();
    private readonly NumericUpDown fishVelocidad = new();
    private readonly CampoTexto elevenLabsClaveApi = new();
    private readonly CheckBox mostrarClaveElevenLabs = new();
    private readonly ThemedComboBox elevenLabsVoz = new();
    private readonly ThemedComboBox elevenLabsModelo = new();
    private readonly NumericUpDown elevenLabsEstabilidad = new();
    private readonly NumericUpDown elevenLabsSimilitud = new();
    private readonly NumericUpDown elevenLabsEstilo = new();
    private readonly NumericUpDown elevenLabsVelocidad = new();
    private readonly CheckBox elevenLabsRefuerzoVoz = new();
    private readonly CampoTexto ttsMonsterClaveApi = new();
    private readonly CheckBox mostrarClaveTtsMonster = new();
    private readonly ThemedComboBox ttsMonsterVoz = new();
    private readonly CheckBox respaldoActivo = new();
    private readonly CheckedListBox respaldoProveedores = new();
    private readonly Panel contenedorProveedor = new();
    private readonly ColumnaAjustes columna = new();
    private readonly ColumnaAjustes columnaAws = new();
    private readonly ColumnaAjustes columnaWindows = new();
    private readonly ColumnaAjustes columnaFish = new();
    private readonly ColumnaAjustes columnaElevenLabs = new();
    private readonly ColumnaAjustes columnaMonster = new();
    private readonly Label estado = new();
    private readonly Label avisoVozLabel = new();
    private readonly AvisoVozEstado? avisoVozEstado;
    private int avisoVozPendiente;
    private int resincronizacionVisiblePendiente;
    private readonly Button probarVoz = BotonesNuevos.Crear("Probar voz", 120);
    private readonly Label pruebaVozEstado = new();
    private readonly TtsVoiceTestRunner pruebaVozRunner;
    private int pruebaVozGeneracion;
    private readonly EstilosAjustes estilos;
    private Control? panelProveedorActivo;
    private bool actualizandoProveedor;
    private bool actualizandoAltoProveedor;
    private bool asignandoClavesPorCodigo;
    private Dictionary<string, string> vocesCloudPorClave = new(StringComparer.Ordinal);
    private Dictionary<string, string> nombresVocesCloudPorClave = new(StringComparer.Ordinal);
    private EstadoControlesVoz estadoGuardado = new();

    public PestanaVoz(
        AppConfig config,
        AppConfig.AwsSecret secret,
        PushToTalkCoordinator pushToTalk,
        AppLogger? logger = null,
        Action? guardarConfig = null,
        Action<AppConfig.AwsSecret>? guardarSecret = null,
        Func<IReadOnlyList<string>>? listarVocesWindows = null,
        IVozOpcionesLoader? cargadorOpciones = null,
        ITtsQueue? queue = null,
        TtsUsageTracker? usageTracker = null,
        Func<IReadOnlyList<MicrophoneDeviceInfo>>? listarMicrofonos = null,
        IVoiceToAiMonitor? voiceToAi = null,
        SttTestRunner? pruebaSttRunner = null,
        AvisoVozEstado? avisoVoz = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.secret = secret ?? throw new ArgumentNullException(nameof(secret));
        this.pushToTalk = pushToTalk ?? throw new ArgumentNullException(nameof(pushToTalk));
        this.voiceToAi = voiceToAi;
        avisoVozEstado = avisoVoz;
        teclaPttPendiente = PushToTalkKey.Normalize(config.AiPushToTalkKey);
        this.logger = logger;
        this.guardarConfig = guardarConfig ?? config.Save;
        this.guardarSecret = guardarSecret ?? SecretProtector.Save;
        vocesCloudPorClave = AppConfig.CopiarVocesCloudPorClave(config.VocesCloudPorClave);
        nombresVocesCloudPorClave = AppConfig.CopiarNombresVocesCloudPorClave(
            config.NombresVocesCloudPorClave);
        AgregarVozRecordadaInicial(
            TtsProvider.FishAudio, secret.FishAudioApiKey, config.FishAudioVoiceId);
        AgregarVozRecordadaInicial(
            TtsProvider.ElevenLabs, secret.ElevenLabsApiKey, config.ElevenLabsVoiceId);
        AgregarVozRecordadaInicial(
            TtsProvider.TtsMonster, secret.TtsMonsterApiKey, config.TtsMonsterVoiceId);
        this.listarMicrofonos = listarMicrofonos ?? MicrophoneDevices.GetInputDevices;
        this.cargadorOpciones = cargadorOpciones ?? new VozOpcionesLoader(listarVocesWindows);
        estilos = new EstilosAjustes(this);
        this.pruebaSttRunner = pruebaSttRunner ?? new SttTestRunner(logger);
        pruebaVozRunner = new TtsVoiceTestRunner(
            logger,
            (configPrueba, secretoPrueba, textoPrueba, token) =>
            {
                if (queue is null || usageTracker is null)
                    return Task.FromException<string?>(new InvalidOperationException());
                var motor = new TtsEngine(configPrueba, secretoPrueba, usageTracker, logger);
                return motor.SynthesizeAsync(textoPrueba, token);
            },
            (audioPath, volumePercent, output, token) =>
            {
                if (queue is null)
                    return Task.FromException(new InvalidOperationException());
                return queue.AddPreparedAsync(
                    "Prueba de voz",
                    TtsVoiceTestRunner.FixedText,
                    audioPath,
                    token,
                    forceLocalPlayback: true,
                    volumePercent: volumePercent,
                    output: output);
            });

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

        columna.Dock = DockStyle.Top;
        columna.Padding = new Padding(Escalar(16), Escalar(12), Escalar(16), Escalar(12));
        columna.Margin = Padding.Empty;
        columna.BackColor = UiColors.Background;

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
        void AgregarFila(string etiqueta, Control control) =>
            columna.AgregarFila(CrearEtiquetaSimple(etiqueta), control, 300, 12, 6);
        void AgregarFilaAncha(string etiqueta, Control control) =>
            columna.AgregarFilaAncha(CrearEtiquetaSimple(etiqueta), control, 12, 6);
        void AgregarFilaEn(ColumnaAjustes destino, string etiqueta, Control control) =>
            destino.AgregarFila(CrearEtiquetaSimple(etiqueta), control, 300, 12, 6);
        void AgregarBloqueEn(ColumnaAjustes destino, string etiqueta, Control control) =>
            destino.AgregarBloque(CrearEtiquetaSimple(etiqueta), control, 4, 6);
        void AgregarAyudaEn(ColumnaAjustes destino, string texto) =>
            destino.AgregarSuelto(CrearAyuda(texto));

        volumen.Name = "volumenVoz";
        ConfigurarNumero(volumen, 0, 100, config.VolumePercent);

        antiguedadMaxima.Name = "antiguedadMaximaVoz";
        ConfigurarNumero(antiguedadMaxima, 0, 600, config.VoiceMaxAgeSeconds);

        ConfigurarCombo(salidaAudio, "salidaAudioVoz");
        salidaAudio.DisplayMember = nameof(AudioOutputDeviceOption.DisplayName);
        salidaAudio.ValueMember = nameof(AudioOutputDeviceOption.DeviceNumber);
        actualizarSalidaAudio.Name = "actualizarSalidaVoz";
        actualizarSalidaAudio.AutoSize = false;
        actualizarSalidaAudio.Height = Escalar(32);
        actualizarSalidaAudio.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        actualizarSalidaAudio.Margin = new Padding(0, 2, 8, Escalar(6));
        actualizarSalidaAudio.Click += (_, _) => CargarSalidasAudio();

        ConfigurarCombo(microfonoPtt, "microfonoPttVoz");
        microfonoPtt.DisplayMember = nameof(MicrophoneOption.DisplayName);
        actualizarMicrofono.Name = "actualizarMicrofonoVoz";
        actualizarMicrofono.AutoSize = false;
        actualizarMicrofono.Height = Escalar(32);
        actualizarMicrofono.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        actualizarMicrofono.Click += (_, _) => CargarMicrofonos();

        pttActivo.Name = "activarPushToTalkVoz";
        pttActivo.Text = "Activar push-to-talk";
        pttActivo.Checked = config.AiPushToTalkEnabled;
        pttActivo.AutoSize = true;
        pttActivo.ForeColor = UiColors.Text;
        pttActivo.BackColor = Color.Transparent;
        pttActivo.Margin = new Padding(0, Escalar(4), 0, Escalar(8));

        pttTecla.Name = "teclaPushToTalkVoz";
        pttTecla.AutoSize = true;
        pttTecla.ForeColor = UiColors.Text;
        pttTecla.BackColor = Color.Transparent;
        pttTecla.Margin = Padding.Empty;
        pttTecla.Text = $"Tecla actual: {PushToTalkKey.GetDisplayName(teclaPttPendiente)}";

        pttElegirTecla.Name = "elegirTeclaPushToTalkVoz";
        pttElegirTecla.Click += async (_, _) => await ElegirTeclaPttAsync();

        pttMensaje.Name = "mensajePushToTalkVoz";
        pttMensaje.AutoSize = true;
        pttMensaje.ForeColor = UiColors.Warning;
        pttMensaje.BackColor = Color.Transparent;
        pttMensaje.Margin = new Padding(0, Escalar(2), 0, Escalar(10));

        pttEstado.Name = "estadoPushToTalkVoz";
        pttEstado.AutoSize = true;
        pttEstado.ForeColor = UiColors.Muted;
        pttEstado.BackColor = Color.Transparent;
        pttEstado.Margin = new Padding(0, Escalar(2), 0, Escalar(10));
        pttEstado.Text = pushToTalk.IsRecording ? "Grabando..." : "Listo";

        aiSttEnabled.Name = "activarVozATextoVoz";
        aiSttEnabled.Text = "Activar voz a texto (Groq)";
        aiSttEnabled.Checked = config.AiSttEnabled;
        aiSttEnabled.AutoSize = true;
        aiSttEnabled.ForeColor = UiColors.Text;
        aiSttEnabled.BackColor = Color.Transparent;
        aiSttEnabled.Margin = Padding.Empty;

        aiVoiceToAiEnabled.Name = "respuestaVozConIaVoz";
        aiVoiceToAiEnabled.Text = "Mandar lo transcripto a la IA y responder por voz";
        aiVoiceToAiEnabled.Checked = config.AiVoiceToAiEnabled;
        aiVoiceToAiEnabled.AutoSize = true;
        aiVoiceToAiEnabled.ForeColor = UiColors.Text;
        aiVoiceToAiEnabled.BackColor = Color.Transparent;
        aiVoiceToAiEnabled.Margin = Padding.Empty;

        avisoVozLabel.Name = "avisoVoz";
        avisoVozLabel.Text = string.Empty;
        avisoVozLabel.AutoSize = false;
        avisoVozLabel.Visible = false;
        avisoVozLabel.Width = 1;
        avisoVozLabel.Height = 0;
        avisoVozLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        avisoVozLabel.AutoEllipsis = true;
        avisoVozLabel.TextAlign = ContentAlignment.MiddleLeft;
        avisoVozLabel.ForeColor = UiColors.Warning;
        avisoVozLabel.BackColor = Color.Transparent;
        avisoVozLabel.Margin = Padding.Empty;

        ConfigurarCampoTexto(aiSttBaseUrl, "urlBaseGroqVoz", config.AiSttBaseUrl);
        ConfigurarCampoTexto(aiSttModel, "modeloGroqVoz", config.AiSttModel);
        ConfigurarCampoTexto(aiSttLanguage, "idiomaGroqVoz", config.AiSttLanguage);
        ConfigurarCampoTexto(aiSttPrompt, "promptGroqVoz", config.AiSttPrompt);
        aiSttPrompt.MaxLength = AppConfig.MaxAiSttPromptLength;
        ConfigurarTextoCifrado(aiSttApiKey, "claveApiGroqVoz", secret.AiSttApiKey);
        ConfigurarMostrarClave(mostrarClaveGroq, "mostrarClaveGroqVoz", aiSttApiKey);

        ConfigurarNumero(
            aiSttMaxAudioSeconds,
            0,
            AppConfig.MaxAiSttAudioSecondsPerDay,
            Math.Clamp(
                config.AiSttMaxAudioSecondsPerDay,
                0,
                AppConfig.MaxAiSttAudioSecondsPerDay));
        var umbralSilencio = double.IsNaN(config.AiSttSilenceThresholdDb)
            ? AppConfig.DefaultAiSttSilenceThresholdDb
            : Math.Clamp(
                config.AiSttSilenceThresholdDb,
                AppConfig.MinAiSttSilenceThresholdDb,
                AppConfig.MaxAiSttSilenceThresholdDb);
        ConfigurarDecimal(
            aiSttSilenceThresholdDb,
            (decimal)AppConfig.MinAiSttSilenceThresholdDb,
            (decimal)AppConfig.MaxAiSttSilenceThresholdDb,
            (decimal)umbralSilencio,
            1m,
            1);
        ConfigurarNumero(
            aiSttMinVoiceMs,
            AppConfig.MinAiSttMinVoiceMs,
            AppConfig.MaxAiSttMinVoiceMs,
            Math.Clamp(
                config.AiSttMinVoiceMs,
                AppConfig.MinAiSttMinVoiceMs,
                AppConfig.MaxAiSttMinVoiceMs));

        AgregarTitulo("Reproducción", primero: true);

        AgregarFilaAncha("Salida de audio", salidaAudio);
        CargarSalidasAudio();
        AgregarAyuda("Las pruebas y el chat usan esta salida de audio.");
        columna.AgregarSuelto(actualizarSalidaAudio);

        AgregarFila("Volumen", volumen);
        AgregarAyuda("De 0 a 100. Se aplica a la reproducción de voz.");

        AgregarFila("Descartar mensajes que esperaron más de (segundos)", antiguedadMaxima);
        AgregarAyuda("0 = nunca. Si hay mucha cola, los mensajes viejos se saltean en vez de hablar tarde.");

        AgregarTitulo("Micrófono (push-to-talk)");
        AgregarFilaAncha("Micrófono", microfonoPtt);
        CargarMicrofonos();
        AgregarAyuda("Micrófono para el push-to-talk. El cambio se aplica al tocar Guardar.");
        columna.AgregarSuelto(actualizarMicrofono);
        columna.AgregarSuelto(pttActivo);
        columna.AgregarSuelto(pttTecla);
        columna.AgregarSuelto(CrearPanelBotones("pushToTalkBotonesVoz", pttElegirTecla));
        columna.AgregarSuelto(pttMensaje);
        columna.AgregarSuelto(pttEstado);

        AgregarTitulo("Voz a texto (Groq)");
        AgregarFila("Voz a texto", aiSttEnabled);
        AgregarAyuda(
            "Al terminar una grabación del push-to-talk se transcribe con Groq y el texto aparece acá abajo.");
        AgregarFila("Respuesta por voz con IA", aiVoiceToAiEnabled);
        AgregarAyuda(
            "Lo que hablás por el micrófono se manda a la IA y la respuesta se dice en voz alta.");
        AgregarFila("URL base", aiSttBaseUrl);
        AgregarFila("Modelo", aiSttModel);
        AgregarFila("Idioma", aiSttLanguage);
        AgregarFila("Palabras que ayudan a la transcripción", aiSttPrompt);
        AgregarAyuda(
            "Nombres que Whisper escribe mal, separados por coma. " +
            "Ej: el nombre de tu bot, tu nombre, nombres de juegos o personajes. " +
            "Máx. 200 caracteres.");
        AgregarFila("Clave API de Groq", aiSttApiKey);
        columna.AgregarSuelto(mostrarClaveGroq);
        columna.AgregarSuelto(CrearEnlaceGroq());
        AgregarAyuda(
            "Si el login de Groq da error, probá entrar desde una ventana de incógnito.");
        AgregarFila("Máximo de segundos de audio por día (0 = sin tope)", aiSttMaxAudioSeconds);
        AgregarAyuda(
            "Por defecto 20000 s, por debajo del límite gratuito de Groq (28800 s). " +
            "También hay un tope fijo de 20 pedidos por minuto y 2000 por día.");
        AgregarFila("Umbral de silencio (dBFS, -80 a -10)", aiSttSilenceThresholdDb);
        AgregarFila("Mínimo de voz para enviar (ms, 0 a 5000)", aiSttMinVoiceMs);
        AgregarAyuda(
            "Si el audio tiene menos voz que el mínimo, se descarta y no se envía a Groq.");

        probarStt.Name = "probarVozATexto";
        probarStt.Click += async (_, _) => await ProbarVozATextoAsync();
        ConfigurarEstadoProveedor(pruebaSttEstado, "resultadoProbarVozATexto", "Sin probar.");
        ConfigurarEstadoProveedor(aiSttEstado, "estadoVozATextoVoz", "Voz a texto: listo");
        aiSttUltimoTexto.Name = "ultimoTextoVozATextoVoz";
        aiSttUltimoTexto.Multiline = true;
        aiSttUltimoTexto.ReadOnly = true;
        aiSttUltimoTexto.ScrollBars = ScrollBars.Vertical;
        aiSttUltimoTexto.WordWrap = true;
        aiSttUltimoTexto.Height = Escalar(80);
        aiSttUltimoTexto.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        aiSttUltimoTexto.BackColor = UiColors.Input;
        aiSttUltimoTexto.ForeColor = UiColors.Text;
        aiSttUltimoTexto.BorderStyle = BorderStyle.FixedSingle;
        aiSttUltimoTexto.Margin = Padding.Empty;
        TemaScrollbars.Aplicar(aiSttUltimoTexto);

        columna.AgregarSuelto(CrearPanelBotones("probarSttBotones", probarStt));
        columna.AgregarSuelto(pruebaSttEstado);
        AgregarAyuda("Prueba con los valores de esta pantalla, sin guardar cambios.");
        columna.AgregarBloque(
            CrearEtiquetaSimple("Estado de voz a texto"), aiSttEstado, 4, 6);
        columna.AgregarBloque(
            CrearEtiquetaSimple("Último texto transcripto"), aiSttUltimoTexto, 4, 6);
        AgregarAyuda("Texto de la última grabación transcripta.");

        ConfigurarColumnaSecundaria(columnaAws);
        ConfigurarColumnaSecundaria(columnaWindows);
        ConfigurarColumnaSecundaria(columnaFish);
        ConfigurarColumnaSecundaria(columnaElevenLabs);
        ConfigurarColumnaSecundaria(columnaMonster);

        ConfigurarTextoCifrado(awsAccessKeyId, "awsAccessKeyId", secret.AccessKeyId);
        ConfigurarTextoCifrado(awsSecretAccessKey, "awsSecretAccessKey", secret.SecretAccessKey);
        ConfigurarTextoCifrado(fishClaveApi, "fishClaveApi", secret.FishAudioApiKey);
        ConfigurarTextoCifrado(elevenLabsClaveApi, "elevenLabsClaveApi", secret.ElevenLabsApiKey);
        ConfigurarTextoCifrado(ttsMonsterClaveApi, "ttsMonsterClaveApi", secret.TtsMonsterApiKey);

        ConfigurarMostrarClave(mostrarClaveFish, "mostrarClaveFish", fishClaveApi);
        ConfigurarMostrarClave(
            mostrarClaveElevenLabs, "mostrarClaveElevenLabs", elevenLabsClaveApi);
        ConfigurarMostrarClave(
            mostrarClaveTtsMonster, "mostrarClaveTtsMonster", ttsMonsterClaveApi);

        mostrarClavesAws.Name = "mostrarClavesAws";
        mostrarClavesAws.Text = "Mostrar claves";
        mostrarClavesAws.AutoSize = true;
        mostrarClavesAws.ForeColor = UiColors.Text;
        mostrarClavesAws.BackColor = Color.Transparent;
        mostrarClavesAws.Margin = new Padding(0, 0, 0, Escalar(8));
        mostrarClavesAws.CheckedChanged += (_, _) =>
        {
            var ocultar = !mostrarClavesAws.Checked;
            awsAccessKeyId.UseSystemPasswordChar = ocultar;
            awsSecretAccessKey.UseSystemPasswordChar = ocultar;
        };

        ConfigurarCombo(awsRegion, "awsRegion");
        awsRegion.DisplayMember = nameof(RegionOpcion.Nombre);
        foreach (var region in RegionesAws)
            awsRegion.Items.Add(region);
        var regionGuardada = config.AwsRegion ?? "";
        if (!string.IsNullOrWhiteSpace(regionGuardada) &&
            !awsRegion.Items.OfType<RegionOpcion>().Any(
                item => string.Equals(item.Id, regionGuardada, StringComparison.OrdinalIgnoreCase)))
        {
            awsRegion.Items.Add(new RegionOpcion(regionGuardada, $"{regionGuardada} (guardada)"));
        }
        if (!string.IsNullOrWhiteSpace(regionGuardada))
        {
            var regionSeleccionada = awsRegion.Items.OfType<RegionOpcion>().FirstOrDefault(
                item => string.Equals(item.Id, regionGuardada, StringComparison.OrdinalIgnoreCase));
            if (regionSeleccionada is not null)
                awsRegion.SelectedItem = regionSeleccionada;
        }
        AjustarAnchoDesplegable(awsRegion);

        ConfigurarCombo(awsVoz, "awsVoz");
        awsVoz.DisplayMember = nameof(VozPollyOpcion.Nombre);
        foreach (var voz in VocesPolly)
            awsVoz.Items.Add(voz);
        var vozGuardada = config.VoiceId ?? "";
        if (!string.IsNullOrWhiteSpace(vozGuardada) &&
            !awsVoz.Items.OfType<VozPollyOpcion>().Any(item => SonMismosIds(item.Id, vozGuardada)))
        {
            awsVoz.Items.Add(new VozPollyOpcion(vozGuardada, $"{vozGuardada} (guardada)", []));
        }
        if (!string.IsNullOrWhiteSpace(vozGuardada))
        {
            var vozSeleccionada = awsVoz.Items.OfType<VozPollyOpcion>().FirstOrDefault(
                item => SonMismosIds(item.Id, vozGuardada));
            if (vozSeleccionada is not null)
                awsVoz.SelectedItem = vozSeleccionada;
        }
        AjustarAnchoDesplegable(awsVoz);

        ConfigurarCombo(awsMotor, "awsMotor");
        PoblarMotores();
        awsVoz.SelectedIndexChanged += (_, _) => PoblarMotores();

        ConfigurarCombo(proveedorVoz, "proveedorVoz");
        proveedorVoz.DisplayMember = nameof(ProveedorOpcion.Nombre);
        var proveedorActual = config.Provider;
        proveedorVoz.Items.Add(new ProveedorOpcion(TtsProvider.AmazonPolly, "Amazon Polly"));
        proveedorVoz.Items.Add(new ProveedorOpcion(TtsProvider.Windows, "Windows (local)"));
        proveedorVoz.Items.Add(new ProveedorOpcion(TtsProvider.FishAudio, "Fish Audio"));
        proveedorVoz.Items.Add(new ProveedorOpcion(TtsProvider.ElevenLabs, "ElevenLabs"));
        proveedorVoz.Items.Add(new ProveedorOpcion(TtsProvider.TtsMonster, "TTS.Monster"));
        AjustarAnchoDesplegable(proveedorVoz);
        var opcionInicial = proveedorVoz.Items.OfType<ProveedorOpcion>().FirstOrDefault(
            item => item.Proveedor == proveedorActual)
            ?? proveedorVoz.Items.OfType<ProveedorOpcion>().FirstOrDefault();
        if (opcionInicial is not null)
            proveedorVoz.SelectedItem = opcionInicial;
        proveedorVoz.SelectedIndexChanged += (_, _) => ActualizarPanelProveedor();

        ConfigurarCombo(windowsVoz, "windowsVoz");
        var windowsGuardada = (config.WindowsVoiceName ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(windowsGuardada))
        {
            windowsVoz.Items.Add(windowsGuardada);
            windowsVoz.SelectedIndex = 0;
        }
        AjustarAnchoDesplegable(windowsVoz);

        ConfigurarEstadoProveedor(windowsEstado, "windowsEstado", "Voces sin cargar.");
        ConfigurarEstadoProveedor(awsEstado, "awsEstado", "Voces sin cargar.");
        ConfigurarEstadoProveedor(fishEstado, "fishEstado", "Voces y modelos sin cargar.");
        ConfigurarEstadoProveedor(
            elevenLabsEstado, "elevenLabsEstado", "Voces y modelos sin cargar.");
        ConfigurarEstadoProveedor(
            ttsMonsterEstado, "ttsMonsterEstado", "Voces sin cargar.");

        ConfigurarBotonCarga(awsCargarVoces, "awsCargarVoces", CargarVocesAwsAsync);
        ConfigurarBotonCarga(windowsCargarVoces, "windowsCargarVoces", CargarVocesWindowsAsync);
        ConfigurarBotonCarga(
            fishCargarVoces,
            "fishCargarVoces",
            () => CargarVocesCloudAsync(
                TtsProvider.FishAudio,
                fishClaveApi,
                fishVoz,
                fishCargarVoces,
                fishEstado,
                "VOZ_CARGAR_FISH_VOCES"));
        ConfigurarBotonCarga(
            fishCargarModelos,
            "fishCargarModelos",
            () => CargarModelosCloudAsync(
                TtsProvider.FishAudio,
                fishClaveApi,
                fishModelo,
                fishCargarModelos,
                fishEstado,
                "VOZ_CARGAR_FISH_MODELOS"));
        ConfigurarBotonCarga(
            elevenLabsCargarVoces,
            "elevenLabsCargarVoces",
            () => CargarVocesCloudAsync(
                TtsProvider.ElevenLabs,
                elevenLabsClaveApi,
                elevenLabsVoz,
                elevenLabsCargarVoces,
                elevenLabsEstado,
                "VOZ_CARGAR_ELEVENLABS_VOCES"));
        ConfigurarBotonCarga(
            elevenLabsCargarModelos,
            "elevenLabsCargarModelos",
            () => CargarModelosCloudAsync(
                TtsProvider.ElevenLabs,
                elevenLabsClaveApi,
                elevenLabsModelo,
                elevenLabsCargarModelos,
                elevenLabsEstado,
                "VOZ_CARGAR_ELEVENLABS_MODELOS"));
        ConfigurarBotonCarga(
            ttsMonsterCargarVoces,
            "ttsMonsterCargarVoces",
            () => CargarVocesCloudAsync(
                TtsProvider.TtsMonster,
                ttsMonsterClaveApi,
                ttsMonsterVoz,
                ttsMonsterCargarVoces,
                ttsMonsterEstado,
                "VOZ_CARGAR_TTSMONSTER_VOCES"));

        ConfigurarCombo(fishVoz, "fishVoz");
        fishVoz.DisplayMember = nameof(CloudTtsVoiceOption.DisplayName);
        fishVoz.ValueMember = nameof(CloudTtsVoiceOption.Id);
        PoblarVozCloud(
            TtsProvider.FishAudio, secret.FishAudioApiKey, fishVoz, config.FishAudioVoiceId);

        ConfigurarCombo(fishModelo, "fishModelo");
        fishModelo.DisplayMember = nameof(CloudTtsModelOption.DisplayName);
        fishModelo.ValueMember = nameof(CloudTtsModelOption.Id);
        PoblarModelosFish(fishModelo, config.FishAudioModel);

        fishVelocidad.Name = "fishVelocidad";
        ConfigurarDecimal(fishVelocidad, 0.5m, 2m, config.FishAudioSpeed, 0.1m);

        ConfigurarCombo(elevenLabsVoz, "elevenLabsVoz");
        elevenLabsVoz.DisplayMember = nameof(CloudTtsVoiceOption.DisplayName);
        elevenLabsVoz.ValueMember = nameof(CloudTtsVoiceOption.Id);
        PoblarVozCloud(
            TtsProvider.ElevenLabs,
            secret.ElevenLabsApiKey,
            elevenLabsVoz,
            config.ElevenLabsVoiceId);

        ConfigurarCombo(elevenLabsModelo, "elevenLabsModelo");
        elevenLabsModelo.DisplayMember = nameof(CloudTtsModelOption.DisplayName);
        elevenLabsModelo.ValueMember = nameof(CloudTtsModelOption.Id);
        PoblarModeloUnico(elevenLabsModelo, config.ElevenLabsModelId);

        elevenLabsEstabilidad.Name = "elevenLabsEstabilidad";
        ConfigurarDecimal(elevenLabsEstabilidad, 0m, 1m, config.ElevenLabsStability, 0.05m);

        elevenLabsSimilitud.Name = "elevenLabsSimilitud";
        ConfigurarDecimal(elevenLabsSimilitud, 0m, 1m, config.ElevenLabsSimilarity, 0.05m);

        elevenLabsEstilo.Name = "elevenLabsEstilo";
        ConfigurarDecimal(elevenLabsEstilo, 0m, 1m, config.ElevenLabsStyle, 0.05m);

        elevenLabsVelocidad.Name = "elevenLabsVelocidad";
        ConfigurarDecimal(elevenLabsVelocidad, 0.7m, 1.2m, config.ElevenLabsSpeed, 0.05m);

        elevenLabsRefuerzoVoz.Name = "elevenLabsRefuerzoVoz";
        elevenLabsRefuerzoVoz.Text = "Refuerzo de similitud de voz";
        elevenLabsRefuerzoVoz.Checked = config.ElevenLabsSpeakerBoost;
        elevenLabsRefuerzoVoz.AutoSize = true;
        elevenLabsRefuerzoVoz.ForeColor = UiColors.Text;
        elevenLabsRefuerzoVoz.BackColor = Color.Transparent;
        elevenLabsRefuerzoVoz.Margin = new Padding(0, Escalar(4), 0, Escalar(8));

        ConfigurarCombo(ttsMonsterVoz, "ttsMonsterVoz");
        ttsMonsterVoz.DisplayMember = nameof(CloudTtsVoiceOption.DisplayName);
        ttsMonsterVoz.ValueMember = nameof(CloudTtsVoiceOption.Id);
        PoblarVozCloud(
            TtsProvider.TtsMonster,
            secret.TtsMonsterApiKey,
            ttsMonsterVoz,
            config.TtsMonsterVoiceId);

        fishClaveApi.TextChanged += (_, _) => ManejarCambioClaveCloud(
            TtsProvider.FishAudio, fishClaveApi, fishVoz, fishCargarVoces);
        elevenLabsClaveApi.TextChanged += (_, _) => ManejarCambioClaveCloud(
            TtsProvider.ElevenLabs, elevenLabsClaveApi, elevenLabsVoz, elevenLabsCargarVoces);
        ttsMonsterClaveApi.TextChanged += (_, _) => ManejarCambioClaveCloud(
            TtsProvider.TtsMonster, ttsMonsterClaveApi, ttsMonsterVoz, ttsMonsterCargarVoces);

        columnaAws.AgregarSuelto(CrearTituloSeccion("Amazon Polly", fuenteTitulo));
        columnaAws.AgregarBloque(CrearEtiquetaSimple("Access key ID"), awsAccessKeyId, 4, 6);
        columnaAws.AgregarBloque(CrearEtiquetaSimple("Secret access key"), awsSecretAccessKey, 4, 6);
        columnaAws.AgregarSuelto(mostrarClavesAws);
        AgregarAyudaEn(columnaAws,
            "El uso de Amazon Polly puede generar cargos. Revisá los precios y beneficios vigentes de tu cuenta antes de usarlo.");
        columnaAws.AgregarSuelto(CrearEnlaceExterno(
            "Cuenta AWS", AwsSignupUrl, "awsLinkCuenta"));
        columnaAws.AgregarSuelto(CrearEnlaceExterno(
            "Precios de Polly", AwsPollyPricingUrl, "awsLinkPrecios"));
        columnaAws.AgregarSuelto(CrearEnlaceExterno(
            "Plan gratuito", AwsFreeTierUrl, "awsLinkPlanGratuito"));
        AgregarFilaEn(columnaAws, "Región de AWS", awsRegion);
        AgregarAyudaEn(columnaAws, "Usá la misma región donde habilitaste Polly en AWS.");
        AgregarFilaEn(columnaAws, "Voz", awsVoz);
        AgregarFilaEn(columnaAws, "Motor", awsMotor);
        AgregarAyudaEn(columnaAws,
            "Neural suena fluido; Generative puede ser más expresivo y costar más.");
        columnaAws.AgregarSuelto(CrearPanelBotones("awsBotones", awsCargarVoces));
        columnaAws.AgregarSuelto(awsEstado);

        columnaWindows.AgregarSuelto(CrearTituloSeccion("Windows (local)", fuenteTitulo));
        AgregarFilaEn(columnaWindows, "Voz española instalada", windowsVoz);
        columnaWindows.AgregarSuelto(CrearPanelBotones("windowsBotones", windowsCargarVoces));
        columnaWindows.AgregarSuelto(windowsEstado);
        AgregarAyudaEn(columnaWindows,
            "Usa las voces instaladas en Windows; no necesita cuenta ni clave de API.");

        columnaFish.AgregarSuelto(CrearTituloSeccion("Fish Audio", fuenteTitulo));
        AgregarBloqueEn(columnaFish, "API key de Fish Audio", fishClaveApi);
        columnaFish.AgregarSuelto(mostrarClaveFish);
        AgregarAyudaEn(columnaFish,
            "S3 Pro Free no consume crédito de API, pero Fish no garantiza latencia ni disponibilidad; los demás modelos sí consumen crédito.");
        columnaFish.AgregarSuelto(CrearEnlaceExterno(
            "Crear API key", FishApiKeyUrl, "fishLinkCrearClave"));
        columnaFish.AgregarSuelto(CrearEnlaceExterno(
            "Precios y API", FishPricingUrl, "fishLinkPrecios"));
        AgregarFilaEn(columnaFish, "Voz española", fishVoz);
        AgregarFilaEn(columnaFish, "Modelo", fishModelo);
        AgregarFilaEn(columnaFish, "Velocidad (0,5–2)", fishVelocidad);
        columnaFish.AgregarSuelto(
            CrearPanelBotones("fishBotones", fishCargarVoces, fishCargarModelos));
        columnaFish.AgregarSuelto(fishEstado);

        columnaElevenLabs.AgregarSuelto(CrearTituloSeccion("ElevenLabs", fuenteTitulo));
        AgregarBloqueEn(columnaElevenLabs, "API key de ElevenLabs", elevenLabsClaveApi);
        columnaElevenLabs.AgregarSuelto(mostrarClaveElevenLabs);
        AgregarAyudaEn(columnaElevenLabs, "El uso consume los créditos de tu plan.");
        columnaElevenLabs.AgregarSuelto(CrearEnlaceExterno(
            "Crear API key", ElevenLabsApiKeyUrl, "elevenLabsLinkCrearClave"));
        columnaElevenLabs.AgregarSuelto(CrearEnlaceExterno(
            "Planes y créditos", ElevenLabsPricingUrl, "elevenLabsLinkPlanes"));
        AgregarFilaEn(columnaElevenLabs, "Voz española", elevenLabsVoz);
        AgregarFilaEn(columnaElevenLabs, "Modelo", elevenLabsModelo);
        AgregarFilaEn(columnaElevenLabs, "Estabilidad", elevenLabsEstabilidad);
        AgregarFilaEn(columnaElevenLabs, "Similitud", elevenLabsSimilitud);
        AgregarFilaEn(columnaElevenLabs, "Exageración de estilo", elevenLabsEstilo);
        AgregarFilaEn(columnaElevenLabs, "Velocidad (0,7–1,2)", elevenLabsVelocidad);
        columnaElevenLabs.AgregarSuelto(elevenLabsRefuerzoVoz);
        AgregarAyudaEn(columnaElevenLabs,
            "Menor estabilidad da más variación; el estilo puede aumentar el consumo.");
        columnaElevenLabs.AgregarSuelto(CrearPanelBotones(
            "elevenLabsBotones",
            elevenLabsCargarVoces,
            elevenLabsCargarModelos));
        columnaElevenLabs.AgregarSuelto(elevenLabsEstado);

        columnaMonster.AgregarSuelto(CrearTituloSeccion("TTS.Monster", fuenteTitulo));
        AgregarBloqueEn(columnaMonster, "API token de TTS.Monster", ttsMonsterClaveApi);
        columnaMonster.AgregarSuelto(mostrarClaveTtsMonster);
        AgregarAyudaEn(columnaMonster,
            "Hasta 500 caracteres por mensaje. La síntesis usa el cupo de tu plan TTS.Monster.");
        columnaMonster.AgregarSuelto(CrearEnlaceExterno(
            "Abrir TTS.Monster", TtsMonsterConsoleUrl, "ttsMonsterLinkConsola"));
        columnaMonster.AgregarSuelto(CrearEnlaceExterno(
            "Documentación de API", TtsMonsterDocsUrl, "ttsMonsterLinkDocumentacion"));
        AgregarFilaEn(columnaMonster, "Voz española", ttsMonsterVoz);
        columnaMonster.AgregarSuelto(
            CrearPanelBotones("ttsMonsterBotones", ttsMonsterCargarVoces));
        columnaMonster.AgregarSuelto(ttsMonsterEstado);

        columnaAws.FinalizarConstruccion();
        columnaWindows.FinalizarConstruccion();
        columnaFish.FinalizarConstruccion();
        columnaElevenLabs.FinalizarConstruccion();
        columnaMonster.FinalizarConstruccion();

        contenedorProveedor.Name = "contenedorProveedor";
        contenedorProveedor.BackColor = UiColors.Background;
        contenedorProveedor.Margin = Padding.Empty;
        contenedorProveedor.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        contenedorProveedor.Height = 1;
        foreach (var panel in new Control[]
                 {
                     columnaAws, columnaWindows, columnaFish, columnaElevenLabs, columnaMonster
                 })
        {
            panel.Dock = DockStyle.Top;
            panel.Visible = false;
            panel.BackColor = UiColors.Background;
            contenedorProveedor.Controls.Add(panel);
        }
        contenedorProveedor.SizeChanged += (_, _) => SincronizarContenedorProveedor();
        columnaAws.SizeChanged += (_, _) => SincronizarContenedorProveedor();
        columnaWindows.SizeChanged += (_, _) => SincronizarContenedorProveedor();
        columnaFish.SizeChanged += (_, _) => SincronizarContenedorProveedor();
        columnaElevenLabs.SizeChanged += (_, _) => SincronizarContenedorProveedor();
        columnaMonster.SizeChanged += (_, _) => SincronizarContenedorProveedor();

        AgregarTitulo("Proveedor de voz");
        AgregarFila("Proveedor", proveedorVoz);
        AgregarAyuda("Elegí el motor de voz.");
        columna.AgregarSuelto(contenedorProveedor);
        columna.AgregarSuelto(avisoVozLabel);

        AgregarTitulo("Probar voz");
        AgregarAyuda("Usa la configuración y las claves actuales sin guardar cambios.");
        probarVoz.Name = "probarVoz";
        probarVoz.Click += async (_, _) => await ProbarVozAsync();
        columna.AgregarSuelto(CrearPanelBotones("probarVozBotones", probarVoz));
        ConfigurarEstadoProveedor(pruebaVozEstado, "probarVozEstado", "Sin probar.");
        columna.AgregarSuelto(pruebaVozEstado);

        AgregarTitulo("Voz de respaldo");
        respaldoActivo.Name = "respaldoActivo";
        respaldoActivo.Text =
            "Activar respaldo automático cuando se agote la cuota del proveedor principal";
        respaldoActivo.Checked = config.TtsFallbackEnabled;
        respaldoActivo.AutoSize = true;
        respaldoActivo.ForeColor = UiColors.Text;
        respaldoActivo.BackColor = Color.Transparent;
        respaldoActivo.Margin = new Padding(0, Escalar(4), 0, Escalar(8));
        columna.AgregarSuelto(respaldoActivo);
        AgregarAyuda(
            "Solo se intenta si el proveedor principal agota su cuota. Los proveedores de respaldo pueden generar cargos.");

        respaldoProveedores.Name = "respaldoProveedores";
        respaldoProveedores.CheckOnClick = true;
        respaldoProveedores.DisplayMember = nameof(RespaldoOpcion.Nombre);
        respaldoProveedores.IntegralHeight = false;
        respaldoProveedores.Height = Escalar(132);
        respaldoProveedores.BackColor = UiColors.Input;
        respaldoProveedores.ForeColor = UiColors.Text;
        respaldoProveedores.BorderStyle = BorderStyle.FixedSingle;
        respaldoProveedores.Margin = Padding.Empty;
        TemaScrollbars.Aplicar(respaldoProveedores);
        columna.AgregarBloque(
            CrearEtiquetaSimple("Proveedores de respaldo (en orden)"),
            respaldoProveedores, 4, 6);

        var botonesRespaldo = new FlowLayoutPanel
        {
            Name = "botonesRespaldo",
            Height = Escalar(40),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        var subirRespaldo = BotonesNuevos.Crear("Subir", 78);
        subirRespaldo.Name = "respaldoSubir";
        subirRespaldo.Click += (_, _) => MoverProveedorRespaldo(-1);
        var bajarRespaldo = BotonesNuevos.Crear("Bajar", 78);
        bajarRespaldo.Name = "respaldoBajar";
        bajarRespaldo.Click += (_, _) => MoverProveedorRespaldo(1);
        botonesRespaldo.Controls.Add(subirRespaldo);
        botonesRespaldo.Controls.Add(bajarRespaldo);
        columna.AgregarSuelto(botonesRespaldo);
        AgregarAyuda("Se intenta primero el proveedor que esté más arriba en la lista.");

        guardar.Name = "guardarVoz";
        guardar.Margin = Padding.Empty;
        guardar.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        guardar.Click += (_, _) => Guardar();

        estado.Name = "estadoVoz";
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
        saveRow.Controls.Add(guardar, 0, 0);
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
        PoblarRespaldo();
        AjustarAlineacion();
        ActualizarPanelProveedor();

        pushToTalk.StatusChanged += ManejarEstadoPtt;
        pushToTalk.KeyMessageChanged += ManejarMensajeTeclaPtt;
        pushToTalk.ErrorMessage += ManejarErrorPtt;

        if (this.voiceToAi is not null)
        {
            this.voiceToAi.StatusChanged += ManejarEstadoVozATexto;
            this.voiceToAi.LastTextChanged += ManejarUltimoTextoVozATexto;
            AplicarValoresActualesVozATexto();
        }

        estadoGuardado = CapturarEstadoControles();
        if (avisoVozEstado is not null)
        {
            avisoVozEstado.Cambio += RecibirCambioAvisoVoz;
            AplicarAvisoVoz();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (voiceToAi is not null)
            AplicarValoresActualesVozATexto();
        AplicarAvisoVoz();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible || IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (Interlocked.Exchange(ref resincronizacionVisiblePendiente, 1) == 1)
            return;

        try
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                Interlocked.Exchange(ref resincronizacionVisiblePendiente, 0);
                if (IsDisposed || Disposing || !IsHandleCreated)
                    return;
                if (panelProveedorActivo is ColumnaAjustes panelActivo && !panelActivo.IsDisposed)
                    panelActivo.Recalcular();
                SincronizarContenedorProveedor();
                if (!columna.IsDisposed)
                    columna.Recalcular();
            }));
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref resincronizacionVisiblePendiente, 0);
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref resincronizacionVisiblePendiente, 0);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref cancellationDisposed, 1) == 0)
        {
            if (voiceToAi is not null)
            {
                voiceToAi.StatusChanged -= ManejarEstadoVozATexto;
                voiceToAi.LastTextChanged -= ManejarUltimoTextoVozATexto;
            }
            if (avisoVozEstado is not null)
                avisoVozEstado.Cambio -= RecibirCambioAvisoVoz;
            pushToTalk.StatusChanged -= ManejarEstadoPtt;
            pushToTalk.KeyMessageChanged -= ManejarMensajeTeclaPtt;
            pushToTalk.ErrorMessage -= ManejarErrorPtt;
            if (Volatile.Read(ref capturaPttEnCurso) != 0)
            {
                Interlocked.Increment(ref capturaPttGeneracion);
                try
                {
                    pushToTalk.CancelKeyCapture();
                }
                catch (Exception ex)
                {
                    logger?.Log("VOZ_PTT_CANCELAR", ex.GetType().Name);
                }
                Interlocked.Exchange(ref capturaPttEnCurso, 0);
            }

            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            CancelarCargasActivas(reiniciarBotones: false);
            pruebaSttGeneracion++;
            pruebaSttRunner.Cancel();
            pruebaSttRunner.Dispose();
            pruebaVozRunner.Dispose();
            cancellation.Dispose();
        }

        base.Dispose(disposing);
    }

    private int Escalar(int pixelesLogicos) => estilos.Escalar(pixelesLogicos);

    private void RecibirCambioAvisoVoz()
    {
        if (IsDisposed || Disposing)
            return;
        if (!IsHandleCreated)
            return;
        if (!InvokeRequired)
        {
            AplicarAvisoVoz();
            return;
        }
        if (Interlocked.Exchange(ref avisoVozPendiente, 1) == 1)
            return;

        try
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                Interlocked.Exchange(ref avisoVozPendiente, 0);
                if (IsDisposed || Disposing)
                    return;
                AplicarAvisoVoz();
            }));
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref avisoVozPendiente, 0);
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref avisoVozPendiente, 0);
        }
    }

    private void AplicarAvisoVoz()
    {
        if (IsDisposed || Disposing || columna.IsDisposed || avisoVozLabel.IsDisposed)
            return;

        var texto = avisoVozEstado?.Texto;
        var visible = !string.IsNullOrWhiteSpace(texto);
        avisoVozLabel.Visible = visible;
        avisoVozLabel.Text = visible ? texto : string.Empty;
        if (visible)
        {
            var ancho = columna.ClientSize.Width - columna.Padding.Horizontal;
            if (ancho <= 0)
                ancho = ClientSize.Width - Padding.Horizontal;
            if (ancho <= 0)
                ancho = Escalar(400);
            var medida = TextRenderer.MeasureText(
                texto,
                avisoVozLabel.Font,
                new Size(Math.Max(1, ancho), int.MaxValue),
                TextFormatFlags.WordBreak);
            avisoVozLabel.Height = Math.Max(Escalar(28), medida.Height + Escalar(12));
        }
        else
        {
            avisoVozLabel.Height = 0;
        }
        columna.Recalcular();
    }

    private void ConfigurarEstadoProveedor(Label etiqueta, string nombre, string texto)
    {
        etiqueta.Name = nombre;
        etiqueta.AutoSize = true;
        etiqueta.ForeColor = UiColors.Muted;
        etiqueta.BackColor = Color.Transparent;
        etiqueta.Margin = new Padding(0, Escalar(2), 0, Escalar(10));
        etiqueta.Text = texto;
    }

    private void EstablecerEstadoCarga(Label estadoCarga, string texto, Color color)
    {
        if (estadoCarga.IsDisposed)
            return;

        estadoCarga.Text = texto;
        estadoCarga.ForeColor = color;

        ColumnaAjustes? columnaEstado = null;
        if (ReferenceEquals(estadoCarga, awsEstado))
            columnaEstado = columnaAws;
        else if (ReferenceEquals(estadoCarga, windowsEstado))
            columnaEstado = columnaWindows;
        else if (ReferenceEquals(estadoCarga, fishEstado))
            columnaEstado = columnaFish;
        else if (ReferenceEquals(estadoCarga, elevenLabsEstado))
            columnaEstado = columnaElevenLabs;
        else if (ReferenceEquals(estadoCarga, ttsMonsterEstado))
            columnaEstado = columnaMonster;
        else if (ReferenceEquals(estadoCarga, pruebaVozEstado))
            columnaEstado = columna;
        else if (ReferenceEquals(estadoCarga, pruebaSttEstado) ||
                 ReferenceEquals(estadoCarga, aiSttEstado))
            columnaEstado = columna;

        if (columnaEstado is null)
            return;

        columnaEstado.Recalcular();
        SincronizarContenedorProveedor();
    }

    private void ConfigurarBotonCarga(Button boton, string nombre, Func<Task> cargar)
    {
        boton.Name = nombre;
        boton.Click += async (_, _) => await cargar();
    }

    private FlowLayoutPanel CrearPanelBotones(string nombre, params Button[] botones)
    {
        var panel = new FlowLayoutPanel
        {
            Name = nombre,
            Height = Escalar(40),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        foreach (var boton in botones)
            panel.Controls.Add(boton);
        return panel;
    }

    private IEnumerable<Button> BotonesCarga() =>
    [
        awsCargarVoces,
        windowsCargarVoces,
        fishCargarVoces,
        fishCargarModelos,
        elevenLabsCargarVoces,
        elevenLabsCargarModelos,
        ttsMonsterCargarVoces
    ];

    private void CancelarCargasActivas(bool reiniciarBotones)
    {
        CancellationTokenSource[] copia;
        lock (cargasLock)
        {
            copia = cargasActivas.ToArray();
            ctsCargas.Clear();
        }
        var activas = estadosCargasActivas.ToArray();

        foreach (var cts in copia)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (!reiniciarBotones)
            return;

        foreach (var (boton, carga) in activas)
        {
            if (carga.Estado.IsDisposed)
                continue;
            EstablecerEstadoCarga(carga.Estado, "Carga cancelada.", UiColors.Muted);
        }
        estadosCargasActivas.Clear();

        foreach (var boton in BotonesCarga())
        {
            generacionCargas.Remove(boton);
            if (!boton.IsDisposed)
                boton.Enabled = true;
        }
    }

    private void CancelarCargaBoton(Button boton)
    {
        CancellationTokenSource? cts;
        lock (cargasLock)
        {
            ctsCargas.TryGetValue(boton, out cts);
            if (cts is not null)
                ctsCargas.Remove(boton);
        }
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        generacionCargas.Remove(boton);
        if (estadosCargasActivas.TryGetValue(boton, out var carga))
        {
            estadosCargasActivas.Remove(boton);
            if (!carga.Estado.IsDisposed)
                EstablecerEstadoCarga(carga.Estado, "Carga cancelada.", UiColors.Muted);
        }
        if (!boton.IsDisposed)
            boton.Enabled = true;
    }

    private bool CargaVigente(
        Button boton,
        int generacion,
        CancellationToken token,
        Func<bool>? validar = null) =>
        !token.IsCancellationRequested &&
        !IsDisposed &&
        !Disposing &&
        !boton.IsDisposed &&
        generacionCargas.TryGetValue(boton, out var actual) &&
        actual == generacion &&
        (validar is null || validar());

    private async Task EjecutarCargaAsync<T>(
        Button boton,
        Label estadoCarga,
        string textoCargando,
        string textoError,
        string eventoError,
        Func<CancellationToken, Task<T>> cargar,
        Action<T> aplicar,
        Func<T, string> textoExito,
        Func<bool>? validar = null)
    {
        if (IsDisposed || Disposing || boton.IsDisposed || !boton.Enabled)
            return;
        if (generacionCargas.ContainsKey(boton))
            return;

        var generacion = ++secuenciaCarga;
        generacionCargas[boton] = generacion;
        boton.Enabled = false;
        if (!estadoCarga.IsDisposed)
        {
            estadosCargasActivas[boton] = (generacion, estadoCarga);
            EstablecerEstadoCarga(estadoCarga, textoCargando, UiColors.Muted);
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        lock (cargasLock)
        {
            cargasActivas.Add(cts);
            ctsCargas[boton] = cts;
        }
        var token = cts.Token;
        try
        {
            var resultado = await cargar(token);
            if (!CargaVigente(boton, generacion, token, validar))
                return;

            aplicar(resultado);
            if (!estadoCarga.IsDisposed)
                EstablecerEstadoCarga(estadoCarga, textoExito(resultado), UiColors.Muted);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!CargaVigente(boton, generacion, token, validar))
                return;

            logger?.Log(eventoError, ex.GetType().Name);
            if (!estadoCarga.IsDisposed)
                EstablecerEstadoCarga(estadoCarga, textoError, UiColors.Error);
        }
        finally
        {
            lock (cargasLock)
            {
                cargasActivas.Remove(cts);
                if (ctsCargas.TryGetValue(boton, out var ctsActual) &&
                    ReferenceEquals(ctsActual, cts))
                {
                    ctsCargas.Remove(boton);
                }
            }
            cts.Dispose();

            if (estadosCargasActivas.TryGetValue(boton, out var carga) &&
                carga.Generacion == generacion)
            {
                estadosCargasActivas.Remove(boton);
            }

            if (!IsDisposed &&
                !Disposing &&
                !boton.IsDisposed &&
                generacionCargas.TryGetValue(boton, out var actual) &&
                actual == generacion)
            {
                generacionCargas.Remove(boton);
                boton.Enabled = true;
            }
        }
    }

    private static VozPollyOpcion CrearVozPolly(
        string id,
        string nombre,
        string codigo,
        params string[] motores) =>
        new(id, $"{nombre} ({codigo})", motores);

    private static string NormalizarIdVoz(string? valor)
    {
        var texto = (valor ?? "").Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(texto.Length);
        foreach (var caracter in texto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) != UnicodeCategory.NonSpacingMark)
                builder.Append(caracter);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool SonMismosIds(string? primero, string? segundo) =>
        string.Equals(
            NormalizarIdVoz(primero),
            NormalizarIdVoz(segundo),
            StringComparison.OrdinalIgnoreCase);

    private void ConfigurarColumnaSecundaria(ColumnaAjustes destino)
    {
        destino.Padding = Padding.Empty;
        destino.Margin = Padding.Empty;
        destino.BackColor = UiColors.Background;
    }

    private void ConfigurarTextoCifrado(CampoTexto campo, string name, string valor)
    {
        campo.Name = name;
        campo.UseSystemPasswordChar = true;
        campo.Text = valor ?? "";
        ConfigurarTexto(campo);
    }

    private void ConfigurarMostrarClave(
        CheckBox checkBox,
        string name,
        CampoTexto campo)
    {
        checkBox.Name = name;
        checkBox.Text = "Mostrar clave";
        checkBox.AutoSize = true;
        checkBox.ForeColor = UiColors.Text;
        checkBox.BackColor = Color.Transparent;
        checkBox.Margin = new Padding(0, 0, 0, Escalar(8));
        checkBox.CheckedChanged += (_, _) =>
        {
            campo.UseSystemPasswordChar = !checkBox.Checked;
        };
    }

    private void PoblarRespaldo()
    {
        var guardados = (config.TtsFallbackProviders ?? [])
            .Where(proveedor => Enum.IsDefined(typeof(TtsProvider), proveedor))
            .Distinct()
            .ToList();
        var ordenados = guardados
            .Concat(ProveedoresRespaldo
                .Select(opcion => opcion.Proveedor)
                .Where(proveedor => !guardados.Contains(proveedor)))
            .Distinct()
            .ToList();

        respaldoProveedores.BeginUpdate();
        try
        {
            respaldoProveedores.Items.Clear();
            foreach (var proveedor in ordenados)
            {
                var opcion = ProveedoresRespaldo.First(item => item.Proveedor == proveedor);
                respaldoProveedores.Items.Add(opcion, guardados.Contains(proveedor));
            }
        }
        finally
        {
            respaldoProveedores.EndUpdate();
        }
    }

    private void MoverProveedorRespaldo(int desplazamiento)
    {
        var indice = respaldoProveedores.SelectedIndex;
        var destino = indice + desplazamiento;
        if (indice < 0 || destino < 0 || destino >= respaldoProveedores.Items.Count)
            return;

        var marcado = respaldoProveedores.GetItemChecked(indice);
        respaldoProveedores.BeginUpdate();
        try
        {
            var item = respaldoProveedores.Items[indice];
            respaldoProveedores.Items.RemoveAt(indice);
            respaldoProveedores.Items.Insert(destino, item);
            respaldoProveedores.SetItemChecked(destino, marcado);
            respaldoProveedores.SelectedIndex = destino;
        }
        finally
        {
            respaldoProveedores.EndUpdate();
        }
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

    private void ConfigurarCampoTexto(CampoTexto campo, string name, string? valor)
    {
        campo.Name = name;
        campo.Text = valor ?? "";
        ConfigurarTexto(campo);
    }

    private LinkLabel CrearEnlaceGroq()
    {
        var link = new LinkLabel
        {
            Name = "enlaceClaveGroqVoz",
            Text = "Conseguir clave de Groq (gratis, sin tarjeta)",
            AutoSize = true,
            LinkColor = UiColors.Accent,
            ActiveLinkColor = UiColors.AccentHover,
            VisitedLinkColor = UiColors.Accent,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Escalar(10))
        };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(GroqKeysUrl) { UseShellExecute = true });
            }
            catch
            {
                MessageBox.Show(
                    this,
                    $"No se pudo abrir el navegador. Copiá la dirección a mano:\n{GroqKeysUrl}",
                    "Abrir enlace",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        };
        return link;
    }

    private LinkLabel CrearEnlaceExterno(string texto, string url, string name)
    {
        var link = new LinkLabel
        {
            Name = name,
            Text = texto,
            AutoSize = true,
            LinkColor = UiColors.Accent,
            ActiveLinkColor = UiColors.AccentHover,
            VisitedLinkColor = UiColors.Accent,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Escalar(10))
        };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                MessageBox.Show(
                    this,
                    $"No se pudo abrir el navegador. Copia la dirección a mano:\n{url}",
                    "Abrir enlace",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        };
        return link;
    }

    private void ConfigurarCombo(ComboBox combo, string name)
    {
        combo.Name = name;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.BackColor = UiColors.Input;
        combo.ForeColor = UiColors.Text;
        combo.FlatStyle = FlatStyle.Flat;
        combo.ItemHeight = Escalar(24);
        combo.Height = Escalar(32);
        combo.Width = Escalar(300);
        combo.Anchor = AnchorStyles.Right;
        combo.Margin = Padding.Empty;
    }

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

    private void ConfigurarDecimal(
        NumericUpDown input,
        decimal minimo,
        decimal maximo,
        decimal valor,
        decimal incremento,
        int decimales = 2)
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

    private void PoblarVozCloud(
        TtsProvider proveedor,
        string? clave,
        ComboBox combo,
        string? vozGuardada)
    {
        combo.Items.Clear();
        var vozId = NormalizarTexto(vozGuardada);
        if (vozId.Length > 0)
        {
            var nombre = AppConfig.ConsultarNombreVozCloud(
                vocesCloudPorClave, nombresVocesCloudPorClave, proveedor, clave, vozId);
            combo.Items.Add(new CloudTtsVoiceOption(
                vozId, nombre ?? $"{vozId} (guardada)"));
        }
        combo.SelectedIndex = combo.Items.Count > 0 ? 0 : -1;
        AjustarAnchoDesplegable(combo);
    }

    private void AgregarVozRecordadaInicial(
        TtsProvider proveedor, string? clave, string? voz)
    {
        var claveVoz = AppConfig.CrearClaveVozCloud(proveedor, clave);
        if (claveVoz is null || vocesCloudPorClave.ContainsKey(claveVoz))
            return;
        var vozId = NormalizarTexto(voz);
        if (vozId.Length == 0)
            return;
        vocesCloudPorClave[claveVoz] = vozId;
    }

    private string ObtenerVozGuardadaCloud(TtsProvider proveedor) => proveedor switch
    {
        TtsProvider.FishAudio => NormalizarTexto(config.FishAudioVoiceId),
        TtsProvider.ElevenLabs => NormalizarTexto(config.ElevenLabsVoiceId),
        TtsProvider.TtsMonster => NormalizarTexto(config.TtsMonsterVoiceId),
        _ => ""
    };

    private static string? ObtenerNombreVozSeleccionada(ComboBox combo, string? vozId)
    {
        var id = NormalizarTexto(vozId);
        if (id.Length == 0)
            return null;
        var item = combo.SelectedItem as CloudTtsVoiceOption;
        if (item is null ||
            !string.Equals(
                NormalizarTexto(item.Id),
                id,
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return NormalizarTexto(item.Name);
    }

    private void SeleccionarVozCloud(
        TtsProvider proveedor,
        string? clave,
        ComboBox combo,
        string? id,
        bool usarPlaceholderSinNombre = true)
    {
        var vozId = NormalizarTexto(id);
        if (vozId.Length == 0)
        {
            combo.SelectedIndex = -1;
            AjustarAnchoDesplegable(combo);
            return;
        }

        var nombre = AppConfig.ConsultarNombreVozCloud(
            vocesCloudPorClave, nombresVocesCloudPorClave, proveedor, clave, vozId);
        var texto = nombre ?? $"{vozId} (guardada)";
        var item = combo.Items.OfType<CloudTtsVoiceOption>().FirstOrDefault(
            opcion => string.Equals(
                NormalizarTexto(opcion.Id),
                vozId,
                StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            item = new CloudTtsVoiceOption(vozId, texto);
            combo.Items.Add(item);
        }
        else if ((nombre is not null || usarPlaceholderSinNombre) &&
                 !string.Equals(item.Name, texto, StringComparison.Ordinal))
        {
            var actualizado = new CloudTtsVoiceOption(item.Id, texto);
            var indice = combo.Items.IndexOf(item);
            combo.Items[indice] = actualizado;
            item = actualizado;
        }
        combo.SelectedItem = item;
        AjustarAnchoDesplegable(combo);
    }

    private void ManejarCambioClaveCloud(
        TtsProvider proveedor,
        CampoTexto campoClave,
        ComboBox comboVoz,
        Button botonCargarVoces)
    {
        if (restaurandoControles || asignandoClavesPorCodigo)
            return;

        CancelarCargaBoton(botonCargarVoces);

        var clave = NormalizarTexto(campoClave.Text);
        if (clave.Length == 0)
            return;

        var recordada = AppConfig.ConsultarVozCloud(
            vocesCloudPorClave, proveedor, clave);
        var voz = !string.IsNullOrWhiteSpace(recordada)
            ? recordada
            : ObtenerVozGuardadaCloud(proveedor);
        SeleccionarVozCloud(proveedor, clave, comboVoz, voz);
    }

    private void PoblarModelosFish(ComboBox combo, string? modeloGuardado)
    {
        var modelos = new List<CloudTtsModelOption>
        {
            new("s3-pro-free", "S3 Pro Free — gratis"),
            new("s3-pro", "S3 Pro — pago"),
            new("s2.1-pro", "S2.1 Pro — pago"),
            new("s2-pro", "S2 Pro — pago"),
            new("drama-3", "Drama 3 — pago")
        };
        var id = modeloGuardado ?? "";
        if (!string.IsNullOrWhiteSpace(id) &&
            !modelos.Any(modelo => string.Equals(modelo.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            modelos.Add(new CloudTtsModelOption(id, $"{id} (guardado)"));
        }

        combo.Items.Clear();
        foreach (var modelo in modelos)
            combo.Items.Add(modelo);
        if (!string.IsNullOrWhiteSpace(id))
        {
            var seleccion = combo.Items.OfType<CloudTtsModelOption>().FirstOrDefault(
                modelo => string.Equals(modelo.Id, id, StringComparison.OrdinalIgnoreCase));
            if (seleccion is not null)
                combo.SelectedItem = seleccion;
        }
        else
        {
            combo.SelectedIndex = -1;
        }
        AjustarAnchoDesplegable(combo);
    }

    private void PoblarModeloUnico(ComboBox combo, string? modeloGuardado)
    {
        combo.Items.Clear();
        if (!string.IsNullOrWhiteSpace(modeloGuardado))
            combo.Items.Add(new CloudTtsModelOption(modeloGuardado, modeloGuardado));
        combo.SelectedIndex = combo.Items.Count > 0 ? 0 : -1;
        AjustarAnchoDesplegable(combo);
    }

    private void AjustarAnchoDesplegable(ComboBox combo)
    {
        var anchoTexto = 0;
        foreach (var item in combo.Items)
        {
            var texto = combo.GetItemText(item) ?? "";
            var medida = TextRenderer.MeasureText(
                texto,
                combo.Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            if (medida.Width > anchoTexto)
                anchoTexto = medida.Width;
        }
        var ancho = anchoTexto + Escalar(24) + SystemInformation.VerticalScrollBarWidth;
        combo.DropDownWidth = Math.Max(combo.Width, ancho);
    }

    private void PoblarMotores(string? motorPreferido = null)
    {
        var voz = awsVoz.SelectedItem as VozPollyOpcion;
        var esPreferidoExplicito = motorPreferido is not null;
        var motorPrevio = (motorPreferido ?? (awsMotor.SelectedItem as string) ?? "").Trim();
        var vozGuardada = config.VoiceId ?? "";
        var motorGuardado = config.Engine ?? "";
        var esVozGuardada = voz is not null && SonMismosIds(voz.Id, vozGuardada);

        var motores = new List<string>();
        if (voz is not null)
        {
            foreach (var motor in voz.Motores)
            {
                if (!string.IsNullOrWhiteSpace(motor) &&
                    !motores.Contains(motor, StringComparer.OrdinalIgnoreCase))
                    motores.Add(motor);
            }
        }
        if (esPreferidoExplicito &&
            !string.IsNullOrWhiteSpace(motorPrevio) &&
            !motores.Contains(motorPrevio, StringComparer.OrdinalIgnoreCase))
        {
            motores.Add(motorPrevio);
        }
        if (esVozGuardada &&
            !string.IsNullOrWhiteSpace(motorGuardado) &&
            !motores.Contains(motorGuardado, StringComparer.OrdinalIgnoreCase))
        {
            motores.Add(motorGuardado);
        }

        awsMotor.BeginUpdate();
        try
        {
            awsMotor.Items.Clear();
            foreach (var motor in motores)
                awsMotor.Items.Add(motor);

            string? seleccion = null;
            if (!string.IsNullOrWhiteSpace(motorPrevio) &&
                motores.Any(motor => motor.Equals(motorPrevio, StringComparison.OrdinalIgnoreCase)) &&
                (esPreferidoExplicito || !esVozGuardada))
                seleccion = motores.First(motor => motor.Equals(motorPrevio, StringComparison.OrdinalIgnoreCase));
            else if (esVozGuardada &&
                     !string.IsNullOrWhiteSpace(motorGuardado) &&
                     motores.Any(motor => motor.Equals(motorGuardado, StringComparison.OrdinalIgnoreCase)))
                seleccion = motores.First(motor => motor.Equals(motorGuardado, StringComparison.OrdinalIgnoreCase));
            else if (!string.IsNullOrWhiteSpace(motorPrevio) &&
                     motores.Any(motor => motor.Equals(motorPrevio, StringComparison.OrdinalIgnoreCase)))
                seleccion = motores.First(motor => motor.Equals(motorPrevio, StringComparison.OrdinalIgnoreCase));
            else if (!esVozGuardada && motores.Count > 0)
                seleccion = motores[0];

            if (seleccion is not null)
                awsMotor.SelectedItem = seleccion;
            else
                awsMotor.SelectedIndex = -1;
        }
        finally
        {
            awsMotor.EndUpdate();
        }
        AjustarAnchoDesplegable(awsMotor);
    }

    private void ActualizarPanelProveedor()
    {
        if (actualizandoProveedor)
            return;

        if (!restaurandoControles)
        {
            CancelarCargasActivas(reiniciarBotones: true);
            CancelarPruebaVoz();
        }

        var opcion = proveedorVoz.SelectedItem as ProveedorOpcion;
        Control destino;
        switch (opcion?.Proveedor)
        {
            case TtsProvider.AmazonPolly:
                destino = columnaAws;
                break;
            case TtsProvider.Windows:
                destino = columnaWindows;
                break;
            case TtsProvider.FishAudio:
                destino = columnaFish;
                break;
            case TtsProvider.ElevenLabs:
                destino = columnaElevenLabs;
                break;
            case TtsProvider.TtsMonster:
                destino = columnaMonster;
                break;
            default:
                destino = columnaAws;
                break;
        }

        actualizandoProveedor = true;
        try
        {
            foreach (Control panel in new Control[]
                     {
                         columnaAws, columnaWindows, columnaFish, columnaElevenLabs, columnaMonster
                     })
            {
                panel.Visible = ReferenceEquals(panel, destino);
            }
            panelProveedorActivo = destino;
        }
        finally
        {
            actualizandoProveedor = false;
        }

        SincronizarContenedorProveedor();
        if (!restaurandoControles && opcion?.Proveedor == TtsProvider.Windows)
            CargarVocesWindowsSiHaceFalta();
    }

    private void SincronizarContenedorProveedor()
    {
        if (actualizandoAltoProveedor || contenedorProveedor.IsDisposed || columna.IsDisposed)
            return;
        if (panelProveedorActivo is null)
            return;

        var cambio = false;
        actualizandoAltoProveedor = true;
        try
        {
            var ancho = contenedorProveedor.ClientSize.Width;
            if (ancho > 0 && panelProveedorActivo.Width != ancho)
            {
                panelProveedorActivo.Width = ancho;
                cambio = true;
            }

            var alto = Math.Max(1, panelProveedorActivo.Height);
            if (contenedorProveedor.Height != alto)
            {
                contenedorProveedor.Height = alto;
                cambio = true;
            }
        }
        finally
        {
            actualizandoAltoProveedor = false;
        }

        if (cambio)
            columna.Recalcular();
    }

    private Task CargarVocesAwsAsync()
    {
        var accessKey = awsAccessKeyId.Text.Trim();
        var secretKey = awsSecretAccessKey.Text.Trim();
        var region = (awsRegion.SelectedItem as RegionOpcion)?.Id?.Trim() ?? "";
        return EjecutarCargaAsync(
            awsCargarVoces,
            awsEstado,
            "Cargando voces…",
            "No se pudieron cargar las voces.",
            "VOZ_CARGAR_POLLY",
            token => cargadorOpciones.CargarVocesPollyAsync(
                accessKey, secretKey, region, token),
            AplicarVocesPolly,
            voces => voces.Count > 0
                ? $"{voces.Count} voces cargadas."
                : "No se encontraron voces en español.");
    }

    private void CargarVocesWindowsSiHaceFalta()
    {
        if (vocesWindowsCargadas)
            return;
        _ = CargarVocesWindowsAsync();
    }

    private Task CargarVocesWindowsAsync()
    {
        return EjecutarCargaAsync(
            windowsCargarVoces,
            windowsEstado,
            "Cargando voces…",
            "No se pudieron leer las voces instaladas en Windows.",
            "VOZ_CARGAR_WINDOWS",
            token => cargadorOpciones.CargarVocesWindowsAsync(token),
            voces =>
            {
                AplicarVocesWindows(voces);
                vocesWindowsCargadas = true;
            },
            voces =>
            {
                var cantidad = ContarVocesWindows(voces);
                return cantidad == 0
                    ? "No hay voces españolas instaladas. Agregá una voz en español desde la configuración de idioma y voz de Windows y volvé a intentar."
                    : $"{cantidad} voces españolas disponibles. El uso local se registra para estadísticas, pero no genera cargos.";
            });
    }

    private Task CargarVocesCloudAsync(
        TtsProvider proveedor,
        CampoTexto campoClave,
        ComboBox combo,
        Button boton,
        Label estadoCarga,
        string eventoError)
    {
        var clave = campoClave.Text.Trim();
        var huella = AppConfig.HuellaClaveVozCloud(proveedor, clave);
        bool CoincideClave() => string.Equals(
            AppConfig.HuellaClaveVozCloud(proveedor, campoClave.Text),
            huella,
            StringComparison.Ordinal);
        return EjecutarCargaAsync(
            boton,
            estadoCarga,
            "Cargando voces…",
            "No se pudieron cargar las voces.",
            eventoError,
            token => cargadorOpciones.CargarVocesCloudAsync(proveedor, clave, token),
            voces => AplicarOpcionesCloud(
                combo,
                voces,
                voz => voz.Id,
                voz => voz.Name,
                (id, nombre) => new CloudTtsVoiceOption(id, nombre)),
            voces => voces.Count > 0
                ? $"{voces.Count} voces cargadas."
                : "No se encontraron voces en español.",
            CoincideClave);
    }

    private Task CargarModelosCloudAsync(
        TtsProvider proveedor,
        CampoTexto campoClave,
        ComboBox combo,
        Button boton,
        Label estadoCarga,
        string eventoError)
    {
        var clave = campoClave.Text.Trim();
        return EjecutarCargaAsync(
            boton,
            estadoCarga,
            "Cargando modelos…",
            "No se pudieron cargar los modelos.",
            eventoError,
            token => cargadorOpciones.CargarModelosCloudAsync(proveedor, clave, token),
            modelos => AplicarOpcionesCloud(
                combo,
                modelos,
                modelo => modelo.Id,
                modelo => modelo.Name,
                (id, nombre) => new CloudTtsModelOption(id, nombre)),
            modelos => modelos.Count > 0
                ? $"{modelos.Count} modelos cargados."
                : "No se encontraron modelos.");
    }

    private void AplicarVocesPolly(IReadOnlyList<TtsEngine.PollyVoiceOption> voces)
    {
        var seleccionada = awsVoz.SelectedItem as VozPollyOpcion;
        var motorPrevio = awsMotor.SelectedItem as string;
        var idSeleccionado = seleccionada?.Id?.Trim() ?? "";
        var nuevas = new List<VozPollyOpcion>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var voz in voces)
        {
            if (voz is null)
                continue;
            var id = (voz.Id ?? "").Trim();
            if (id.Length == 0 || !vistos.Add(NormalizarIdVoz(id)))
                continue;

            var nombreBase = (voz.Name ?? "").Trim();
            if (nombreBase.Length == 0)
                nombreBase = id;
            var codigo = (voz.LanguageCode ?? "").Trim();
            var nombre = codigo.Length > 0 ? $"{nombreBase} ({codigo})" : nombreBase;
            var motores = (voz.SupportedEngines ?? Array.Empty<string>())
                .Where(motor => !string.IsNullOrWhiteSpace(motor))
                .Select(motor => motor.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            nuevas.Add(new VozPollyOpcion(id, nombre, motores));
        }

        if (idSeleccionado.Length > 0 && !vistos.Contains(NormalizarIdVoz(idSeleccionado)))
        {
            nuevas.Add(seleccionada ??
                new VozPollyOpcion(idSeleccionado, $"{idSeleccionado} (actual)", []));
        }

        awsVoz.BeginUpdate();
        try
        {
            awsVoz.Items.Clear();
            foreach (var voz in nuevas)
                awsVoz.Items.Add(voz);
            var indice = -1;
            if (idSeleccionado.Length > 0)
            {
                for (var i = 0; i < nuevas.Count; i++)
                {
                    if (SonMismosIds(nuevas[i].Id, idSeleccionado))
                    {
                        indice = i;
                        break;
                    }
                }
            }
            awsVoz.SelectedIndex = indice;
        }
        finally
        {
            awsVoz.EndUpdate();
        }
        AjustarAnchoDesplegable(awsVoz);
        PoblarMotores(motorPrevio);
    }

    private static int ContarVocesWindows(IReadOnlyList<string> voces) =>
        voces
            .Select(voz => (voz ?? "").Trim())
            .Where(voz => voz.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    private void AplicarVocesWindows(IReadOnlyList<string> voces)
    {
        var seleccionada = (windowsVoz.SelectedItem as string ?? "").Trim();
        var nombres = new List<string>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var voz in voces)
        {
            var nombre = (voz ?? "").Trim();
            if (nombre.Length == 0 || !vistos.Add(nombre))
                continue;
            nombres.Add(nombre);
        }

        if (seleccionada.Length > 0 && !vistos.Contains(seleccionada))
            nombres.Add(seleccionada);

        windowsVoz.BeginUpdate();
        try
        {
            windowsVoz.Items.Clear();
            foreach (var nombre in nombres)
                windowsVoz.Items.Add(nombre);
            var indice = -1;
            if (seleccionada.Length > 0)
            {
                for (var i = 0; i < nombres.Count; i++)
                {
                    if (nombres[i].Equals(seleccionada, StringComparison.OrdinalIgnoreCase))
                    {
                        indice = i;
                        break;
                    }
                }
            }
            windowsVoz.SelectedIndex = indice;
        }
        finally
        {
            windowsVoz.EndUpdate();
        }
        AjustarAnchoDesplegable(windowsVoz);
    }

    private void AplicarOpcionesCloud<T>(
        ComboBox combo,
        IReadOnlyList<T> recibidas,
        Func<T, string?> obtenerId,
        Func<T, string?> obtenerNombre,
        Func<string, string, T> crear) where T : class
    {
        var seleccionada = combo.SelectedItem as T;
        var idSeleccionado = seleccionada is null
            ? ""
            : (obtenerId(seleccionada) ?? "").Trim();
        var nuevas = new List<T>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in recibidas)
        {
            if (item is null)
                continue;
            var id = (obtenerId(item) ?? "").Trim();
            if (id.Length == 0 || !vistos.Add(id))
                continue;
            var nombre = (obtenerNombre(item) ?? "").Trim();
            nuevas.Add(crear(id, nombre.Length > 0 ? nombre : id));
        }

        if (idSeleccionado.Length > 0 && !vistos.Contains(idSeleccionado))
        {
            var nombre = seleccionada is null
                ? ""
                : (obtenerNombre(seleccionada) ?? "").Trim();
            if (nombre.Length == 0)
                nombre = $"{idSeleccionado} (actual)";
            nuevas.Add(crear(idSeleccionado, nombre));
        }

        combo.BeginUpdate();
        try
        {
            combo.Items.Clear();
            foreach (var item in nuevas)
                combo.Items.Add(item);
            var indice = -1;
            if (idSeleccionado.Length > 0)
            {
                for (var i = 0; i < nuevas.Count; i++)
                {
                    if (string.Equals(
                            (obtenerId(nuevas[i]) ?? "").Trim(),
                            idSeleccionado,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        indice = i;
                        break;
                    }
                }
            }
            combo.SelectedIndex = indice;
        }
        finally
        {
            combo.EndUpdate();
        }
        AjustarAnchoDesplegable(combo);
    }

    private static bool ClaveCambio(string? textoCampo, string? valorAnterior) =>
        !string.Equals(
            (textoCampo ?? "").Trim(),
            (valorAnterior ?? "").Trim(),
            StringComparison.Ordinal);

    private void CargarSalidasAudio()
    {
        if (IsDisposed || Disposing || salidaAudio.IsDisposed)
            return;

        var seleccionada = salidaAudio.SelectedItem as AudioOutputDeviceOption;
        var numero = seleccionada?.DeviceNumber ?? config.AudioOutputDeviceNumber;
        var nombre = seleccionada?.Name ?? config.AudioOutputDeviceName;

        IReadOnlyList<AudioOutputDeviceOption>? enumerados = null;
        try
        {
            enumerados = AudioOutputDeviceService.Enumerate();
        }
        catch (Exception ex)
        {
            logger?.Log("VOZ_SALIDA_AUDIO", ex.GetType().Name);
        }

        var (opciones, elegida) =
            AudioOutputSelection.ConstruirOpciones(enumerados, numero, nombre);

        salidaAudio.BeginUpdate();
        try
        {
            salidaAudio.Items.Clear();
            foreach (var opcion in opciones)
                salidaAudio.Items.Add(opcion);
            salidaAudio.SelectedItem = elegida;
        }
        finally
        {
            salidaAudio.EndUpdate();
        }

        AjustarAnchoDesplegable(salidaAudio);
    }

    private void CargarMicrofonos()
    {
        if (IsDisposed || Disposing || microfonoPtt.IsDisposed)
            return;

        var nombre = (microfonoPtt.SelectedItem as MicrophoneOption)?.DeviceName
            ?? config.AiPushToTalkDevice;

        IReadOnlyList<MicrophoneDeviceInfo>? dispositivos = null;
        try
        {
            dispositivos = listarMicrofonos();
        }
        catch (Exception ex)
        {
            logger?.Log("VOZ_MICROFONO", ex.GetType().Name);
        }

        var (opciones, elegida) =
            MicrophoneSelection.BuildOptions(dispositivos, nombre);

        microfonoPtt.BeginUpdate();
        try
        {
            microfonoPtt.Items.Clear();
            foreach (var opcion in opciones)
                microfonoPtt.Items.Add(opcion);
            microfonoPtt.SelectedItem = elegida;
        }
        finally
        {
            microfonoPtt.EndUpdate();
        }

        AjustarAnchoDesplegable(microfonoPtt);
    }

    private void AplicarValoresActualesVozATexto()
    {
        if (IsDisposed || Disposing || voiceToAi is null)
            return;
        if (!aiSttEstado.IsDisposed)
        {
            var estadoActual = voiceToAi.LastStatus;
            if (string.IsNullOrWhiteSpace(estadoActual))
                estadoActual = "Voz a texto: listo";
            EstablecerEstadoCarga(
                aiSttEstado,
                estadoActual,
                voiceToAi.LastStatusWarning ? UiColors.Warning : UiColors.Muted);
        }
        if (!aiSttUltimoTexto.IsDisposed)
        {
            var textoActual = voiceToAi.LastText ?? "";
            if (!string.Equals(aiSttUltimoTexto.Text, textoActual, StringComparison.Ordinal))
                aiSttUltimoTexto.Text = textoActual;
        }
    }

    private void ManejarEstadoVozATexto(string texto, bool warning)
    {
        EjecutarEnUiVozATexto(() =>
        {
            if (aiSttEstado.IsDisposed)
                return;
            EstablecerEstadoCarga(
                aiSttEstado,
                texto ?? "",
                warning ? UiColors.Warning : UiColors.Muted);
        });
    }

    private void ManejarUltimoTextoVozATexto(string texto)
    {
        EjecutarEnUiVozATexto(() =>
        {
            if (aiSttUltimoTexto.IsDisposed)
                return;
            var nuevo = texto ?? "";
            if (!string.Equals(aiSttUltimoTexto.Text, nuevo, StringComparison.Ordinal))
                aiSttUltimoTexto.Text = nuevo;
        });
    }

    private void EjecutarEnUiVozATexto(Action accion)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (!IsDisposed && !Disposing)
                        accion();
                }));
            }
            catch (InvalidOperationException)
            {
            }
            return;
        }

        accion();
    }

    private async Task ProbarVozATextoAsync()
    {
        if (IsDisposed || Disposing || probarStt.IsDisposed || !probarStt.Enabled)
            return;

        var baseUrl = aiSttBaseUrl.Text.Trim();
        var apiKey = aiSttApiKey.Text.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey))
        {
            EstablecerEstadoCarga(
                pruebaSttEstado,
                "Falta completar URL y clave de Groq.",
                UiColors.Warning);
            return;
        }

        var model = aiSttModel.Text.Trim();
        var language = aiSttLanguage.Text.Trim();
        var generacion = ++pruebaSttGeneracion;
        probarStt.Enabled = false;
        EstablecerEstadoCarga(pruebaSttEstado, "Probando...", UiColors.Muted);
        try
        {
            var resultado = await pruebaSttRunner.RunAsync(
                baseUrl, apiKey, model, language, cancellation.Token);
            if (IsDisposed || Disposing || generacion != pruebaSttGeneracion)
                return;

            switch (resultado.Kind)
            {
                case SttTestOutcomeKind.Exito:
                    var elapsed = resultado.ElapsedSeconds.ToString(
                        "0.0", CultureInfo.InvariantCulture);
                    string mensaje;
                    if (!string.IsNullOrEmpty(resultado.Text))
                    {
                        var texto = resultado.Text.Length > 120
                            ? resultado.Text[..120]
                            : resultado.Text;
                        mensaje = "OK (" + elapsed + " s): " + texto;
                    }
                    else
                    {
                        mensaje = "OK (" + elapsed + " s): la clave funciona";
                    }
                    EstablecerEstadoCarga(
                        pruebaSttEstado, mensaje, UiColors.Muted);
                    break;
                case SttTestOutcomeKind.Cancelado:
                    EstablecerEstadoCarga(
                        pruebaSttEstado, "Prueba cancelada.", UiColors.Muted);
                    break;
                case SttTestOutcomeKind.Ocupado:
                    EstablecerEstadoCarga(
                        pruebaSttEstado, "Ya hay una prueba en curso.", UiColors.Warning);
                    break;
                default:
                    var detalle = string.IsNullOrWhiteSpace(resultado.Message)
                        ? "no se pudo probar la clave."
                        : resultado.Message;
                    EstablecerEstadoCarga(
                        pruebaSttEstado, "Falló: " + detalle, UiColors.Error);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing && generacion == pruebaSttGeneracion)
            {
                logger?.Log("VOZ_STT_PROBAR", ex.GetType().Name);
                EstablecerEstadoCarga(
                    pruebaSttEstado,
                    "Falló: no se pudo probar la clave.",
                    UiColors.Error);
            }
        }
        finally
        {
            if (!IsDisposed &&
                !Disposing &&
                !probarStt.IsDisposed &&
                generacion == pruebaSttGeneracion)
            {
                probarStt.Enabled = true;
            }
        }
    }

    private AppConfig CrearConfigPrueba()
    {
        var copia = TtsVoiceTestRunner.CopyConfig(config);
        if ((proveedorVoz.SelectedItem as ProveedorOpcion)?.Proveedor is TtsProvider proveedor)
            copia.Provider = proveedor;
        if (salidaAudio.SelectedItem is AudioOutputDeviceOption salida)
        {
            copia.AudioOutputDeviceNumber = salida.DeviceNumber;
            copia.AudioOutputDeviceName = salida.Name;
        }
        copia.VolumePercent = (int)volumen.Value;
        copia.VoiceMaxAgeSeconds = (int)antiguedadMaxima.Value;

        if (awsRegion.SelectedItem is RegionOpcion region)
            copia.AwsRegion = region.Id;
        if (awsVoz.SelectedItem is VozPollyOpcion vozPolly)
            copia.VoiceId = vozPolly.Id;
        if (awsMotor.SelectedItem is string motor && !string.IsNullOrWhiteSpace(motor))
            copia.Engine = motor;
        if (windowsVoz.SelectedItem is string vozWindows)
            copia.WindowsVoiceName = vozWindows.Trim();

        if (fishVoz.SelectedItem is CloudTtsVoiceOption vozFish)
            copia.FishAudioVoiceId = vozFish.Id;
        if (fishModelo.SelectedItem is CloudTtsModelOption modeloFish)
            copia.FishAudioModel = modeloFish.Id;
        copia.FishAudioSpeed = fishVelocidad.Value;

        if (elevenLabsVoz.SelectedItem is CloudTtsVoiceOption vozElevenLabs)
            copia.ElevenLabsVoiceId = vozElevenLabs.Id;
        if (elevenLabsModelo.SelectedItem is CloudTtsModelOption modeloElevenLabs)
            copia.ElevenLabsModelId = modeloElevenLabs.Id;
        copia.ElevenLabsStability = elevenLabsEstabilidad.Value;
        copia.ElevenLabsSimilarity = elevenLabsSimilitud.Value;
        copia.ElevenLabsStyle = elevenLabsEstilo.Value;
        copia.ElevenLabsSpeed = elevenLabsVelocidad.Value;
        copia.ElevenLabsSpeakerBoost = elevenLabsRefuerzoVoz.Checked;

        if (ttsMonsterVoz.SelectedItem is CloudTtsVoiceOption vozMonster)
            copia.TtsMonsterVoiceId = vozMonster.Id;

        copia.TtsFallbackEnabled = false;
        copia.TtsFallbackProviders = [];
        return copia;
    }

    private AppConfig.AwsSecret CrearSecretoPrueba()
    {
        var copia = TtsVoiceTestRunner.CopySecret(secret);
        copia.AccessKeyId = awsAccessKeyId.Text.Trim();
        copia.SecretAccessKey = awsSecretAccessKey.Text.Trim();
        copia.FishAudioApiKey = fishClaveApi.Text.Trim();
        copia.ElevenLabsApiKey = elevenLabsClaveApi.Text.Trim();
        copia.TtsMonsterApiKey = ttsMonsterClaveApi.Text.Trim();
        return copia;
    }

    private async Task ProbarVozAsync()
    {
        if (IsDisposed || Disposing || probarVoz.IsDisposed || !probarVoz.Enabled)
            return;

        if (salidaAudio.SelectedItem is not AudioOutputDeviceOption salidaElegida ||
            !AudioOutputSelection.EstaDisponible(
                salidaElegida, AudioOutputDeviceService.Enumerate))
        {
            EstablecerEstadoCarga(
                pruebaVozEstado,
                "La salida de audio elegida no está disponible.",
                UiColors.Warning);
            return;
        }

        var generacion = ++pruebaVozGeneracion;
        probarVoz.Enabled = false;
        EstablecerEstadoCarga(pruebaVozEstado, "Probando voz…", UiColors.Muted);
        try
        {
            var configPrueba = CrearConfigPrueba();
            var secretoPrueba = CrearSecretoPrueba();
            var resultado = await pruebaVozRunner.RunAsync(
                configPrueba, secretoPrueba, cancellation.Token);
            if (IsDisposed || Disposing || generacion != pruebaVozGeneracion)
                return;

            switch (resultado)
            {
                case TtsVoiceTestResult.Exito:
                    EstablecerEstadoCarga(
                        pruebaVozEstado, "Prueba enviada a la cola.", UiColors.Muted);
                    break;
                case TtsVoiceTestResult.Cancelado:
                    EstablecerEstadoCarga(
                        pruebaVozEstado, "Prueba cancelada.", UiColors.Muted);
                    break;
                case TtsVoiceTestResult.Error:
                    EstablecerEstadoCarga(
                        pruebaVozEstado, "No se pudo probar la voz.", UiColors.Error);
                    break;
                case TtsVoiceTestResult.Ocupado:
                    EstablecerEstadoCarga(
                        pruebaVozEstado, "Sin probar.", UiColors.Muted);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing && generacion == pruebaVozGeneracion)
            {
                logger?.Log("VOZ_PROBAR", ex.GetType().Name);
                EstablecerEstadoCarga(
                    pruebaVozEstado, "No se pudo probar la voz.", UiColors.Error);
            }
        }
        finally
        {
            if (!IsDisposed &&
                !Disposing &&
                !probarVoz.IsDisposed &&
                generacion == pruebaVozGeneracion)
            {
                probarVoz.Enabled = true;
            }
        }
    }

    private void CancelarPruebaVoz()
    {
        pruebaVozGeneracion++;
        pruebaVozRunner.Cancel();
        if (!IsDisposed && !Disposing && !probarVoz.IsDisposed)
            probarVoz.Enabled = true;
        if (!Disposing && !pruebaVozEstado.IsDisposed)
            EstablecerEstadoCarga(pruebaVozEstado, "Sin probar.", UiColors.Muted);
    }

    private async Task ElegirTeclaPttAsync()
    {
        if (IsDisposed || Disposing ||
            Interlocked.CompareExchange(ref capturaPttEnCurso, 1, 0) != 0)
        {
            return;
        }

        var generacion = Interlocked.Increment(ref capturaPttGeneracion);
        try
        {
            if (guardar.IsDisposed || pttElegirTecla.IsDisposed)
                return;

            guardar.Enabled = false;
            pttElegirTecla.Enabled = false;
            pttElegirTecla.Text = "Presioná una tecla (Esc para cancelar)";
            RecalcularPtt();

            var resultado = await pushToTalk.CaptureKeyPendingAsync();
            if (IsDisposed || Disposing ||
                generacion != Volatile.Read(ref capturaPttGeneracion))
            {
                return;
            }

            if (resultado.Status == KeyCaptureStatus.Captured &&
                !string.IsNullOrWhiteSpace(resultado.KeyName))
            {
                teclaPttPendiente = PushToTalkKey.Normalize(resultado.KeyName);
                ActualizarEtiquetaTeclaPtt();
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing &&
                generacion == Volatile.Read(ref capturaPttGeneracion))
            {
                logger?.Log("VOZ_PTT_TECLA", ex.GetType().Name);
                pttMensaje.Text = "No se pudo elegir la tecla.";
                pttMensaje.ForeColor = UiColors.Warning;
                RecalcularPtt();
            }
        }
        finally
        {
            if (generacion == Volatile.Read(ref capturaPttGeneracion))
            {
                Interlocked.Exchange(ref capturaPttEnCurso, 0);
                if (!IsDisposed && !Disposing)
                {
                    if (!guardar.IsDisposed)
                        guardar.Enabled = true;
                    if (!pttElegirTecla.IsDisposed)
                    {
                        pttElegirTecla.Enabled = true;
                        pttElegirTecla.Text = "Elegir tecla";
                        RecalcularPtt();
                    }
                }
            }
        }
    }

    private void ManejarEstadoPtt(string texto)
    {
        EjecutarEnUiPtt(() =>
        {
            if (pttEstado.IsDisposed)
                return;
            var nuevo = texto ?? "";
            if (string.Equals(pttEstado.Text, nuevo, StringComparison.Ordinal))
                return;
            pttEstado.Text = nuevo;
            RecalcularPtt();
        });
    }

    private void ManejarMensajeTeclaPtt(string texto)
    {
        EjecutarEnUiPtt(() =>
        {
            if (pttMensaje.IsDisposed)
                return;
            var nuevo = texto ?? "";
            if (string.Equals(pttMensaje.Text, nuevo, StringComparison.Ordinal))
                return;
            pttMensaje.Text = nuevo;
            pttMensaje.ForeColor = string.IsNullOrEmpty(nuevo)
                ? UiColors.Muted
                : UiColors.Warning;
            RecalcularPtt();
        });
    }

    private void ManejarErrorPtt(string texto)
    {
        EjecutarEnUiPtt(() =>
        {
            errorAplicacionPtt = true;
            if (estado.IsDisposed)
                return;
            EstablecerEstado(texto ?? "", UiColors.Warning);
        });
    }

    private void EjecutarEnUiPtt(Action accion)
    {
        if (IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            if (!IsHandleCreated)
                return;
            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (!IsDisposed && !Disposing)
                        accion();
                }));
            }
            catch (InvalidOperationException)
            {
            }
            return;
        }

        accion();
    }

    private void ActualizarEtiquetaTeclaPtt()
    {
        if (pttTecla.IsDisposed)
            return;
        pttTecla.Text = $"Tecla actual: {PushToTalkKey.GetDisplayName(teclaPttPendiente)}";
        RecalcularPtt();
    }

    private void RecalcularPtt()
    {
        if (IsDisposed || Disposing || columna.IsDisposed)
            return;
        columna.Recalcular();
    }

    private void Recalcular()
    {
        if (IsDisposed || Disposing || columna.IsDisposed)
            return;
        columna.Recalcular();
    }

    private void EstablecerEstado(string texto, Color color)
    {
        if (estado.IsDisposed)
            return;
        estado.Text = texto;
        estado.ForeColor = color;
        Recalcular();
    }

    public bool HayCambios =>
        Volatile.Read(ref capturaPttEnCurso) != 0 ||
        !MismoEstado(CapturarEstadoControles(), estadoGuardado);

    public bool GuardarCambios() => Guardar();

    public void DescartarCambios()
    {
        CancelarCargasActivas(reiniciarBotones: true);
        CancelarPruebaVoz();

        Interlocked.Increment(ref capturaPttGeneracion);
        Interlocked.Exchange(ref capturaPttEnCurso, 0);
        try
        {
            pushToTalk.CancelKeyCapture();
        }
        catch (Exception ex)
        {
            logger?.Log("VOZ_PTT_CANCELAR", ex.GetType().Name);
        }

        pruebaSttGeneracion++;
        pruebaSttRunner.Cancel();
        if (!probarStt.IsDisposed)
            probarStt.Enabled = true;
        if (!pruebaSttEstado.IsDisposed)
            EstablecerEstadoCarga(pruebaSttEstado, "Sin probar.", UiColors.Muted);
        if (voiceToAi is not null)
        {
            AplicarValoresActualesVozATexto();
        }
        else
        {
            if (!aiSttEstado.IsDisposed)
                EstablecerEstadoCarga(aiSttEstado, "Voz a texto: listo", UiColors.Muted);
            if (!aiSttUltimoTexto.IsDisposed)
                aiSttUltimoTexto.Text = "";
        }

        restaurandoControles = true;
        try
        {
            AplicarEstadoGuardadoAControles();
        }
        finally
        {
            restaurandoControles = false;
        }

        EstablecerEstado("", UiColors.Muted);
        RecalcularPtt();
    }

    private static string NormalizarTexto(string? texto) => (texto ?? "").Trim();

    private List<TtsProvider> ObtenerRespaldoSeleccionados() =>
        respaldoProveedores.CheckedItems
            .OfType<RespaldoOpcion>()
            .Select(opcion => opcion.Proveedor)
            .Distinct()
            .ToList();

    private EstadoControlesVoz CapturarEstadoControles()
    {
        var salida = salidaAudio.SelectedItem as AudioOutputDeviceOption;
        var microfono = microfonoPtt.SelectedItem as MicrophoneOption;
        return new EstadoControlesVoz
        {
            Volumen = (int)volumen.Value,
            AntiguedadMaxima = (int)antiguedadMaxima.Value,
            AudioHaySeleccion = salida is not null,
            AudioNumero = salida?.DeviceNumber ?? 0,
            AudioNombre = NormalizarTexto(salida?.Name),
            AudioDisplay = salida?.DisplayName ?? "",
            AudioDisponible = salida?.Disponible ?? false,
            MicrofonoHaySeleccion = microfono is not null,
            Microfono = MicrophoneDevices.NormalizeDeviceName(microfono?.DeviceName),
            MicrofonoDisplay = microfono?.DisplayName ?? "",
            MicrofonoDisponible = microfono?.Disponible ?? false,
            PttActivo = pttActivo.Checked,
            PttTecla = PushToTalkKey.Normalize(teclaPttPendiente),
            AiSttEnabled = aiSttEnabled.Checked,
            AiVoiceToAiEnabled = aiVoiceToAiEnabled.Checked,
            AiSttBaseUrl = NormalizarTexto(aiSttBaseUrl.Text),
            AiSttModel = NormalizarTexto(aiSttModel.Text),
            AiSttLanguage = NormalizarTexto(aiSttLanguage.Text),
            AiSttPrompt = AppConfig.NormalizeAiSttPrompt(aiSttPrompt.Text),
            AiSttApiKey = NormalizarTexto(aiSttApiKey.Text),
            AiSttMaxAudioSeconds = Math.Clamp(
                (int)aiSttMaxAudioSeconds.Value,
                0,
                AppConfig.MaxAiSttAudioSecondsPerDay),
            AiSttSilenceThresholdDb = Math.Clamp(
                aiSttSilenceThresholdDb.Value,
                (decimal)AppConfig.MinAiSttSilenceThresholdDb,
                (decimal)AppConfig.MaxAiSttSilenceThresholdDb),
            AiSttMinVoiceMs = (int)Math.Clamp(
                aiSttMinVoiceMs.Value,
                (decimal)AppConfig.MinAiSttMinVoiceMs,
                (decimal)AppConfig.MaxAiSttMinVoiceMs),
            Proveedor = (proveedorVoz.SelectedItem as ProveedorOpcion)?.Proveedor,
            AwsRegion = NormalizarTexto((awsRegion.SelectedItem as RegionOpcion)?.Id),
            AwsVoz = NormalizarTexto((awsVoz.SelectedItem as VozPollyOpcion)?.Id),
            AwsMotor = NormalizarTexto(awsMotor.SelectedItem as string),
            AwsAccessKeyId = NormalizarTexto(awsAccessKeyId.Text),
            AwsSecretAccessKey = NormalizarTexto(awsSecretAccessKey.Text),
            WindowsVoz = NormalizarTexto(windowsVoz.SelectedItem as string),
            FishClaveApi = NormalizarTexto(fishClaveApi.Text),
            FishVoz = NormalizarTexto((fishVoz.SelectedItem as CloudTtsVoiceOption)?.Id),
            FishModelo = NormalizarTexto((fishModelo.SelectedItem as CloudTtsModelOption)?.Id),
            FishVelocidad = fishVelocidad.Value,
            ElevenLabsClaveApi = NormalizarTexto(elevenLabsClaveApi.Text),
            ElevenLabsVoz = NormalizarTexto(
                (elevenLabsVoz.SelectedItem as CloudTtsVoiceOption)?.Id),
            ElevenLabsModelo = NormalizarTexto(
                (elevenLabsModelo.SelectedItem as CloudTtsModelOption)?.Id),
            ElevenLabsEstabilidad = elevenLabsEstabilidad.Value,
            ElevenLabsSimilitud = elevenLabsSimilitud.Value,
            ElevenLabsEstilo = elevenLabsEstilo.Value,
            ElevenLabsVelocidad = elevenLabsVelocidad.Value,
            ElevenLabsRefuerzo = elevenLabsRefuerzoVoz.Checked,
            TtsMonsterClaveApi = NormalizarTexto(ttsMonsterClaveApi.Text),
            TtsMonsterVoz = NormalizarTexto(
                (ttsMonsterVoz.SelectedItem as CloudTtsVoiceOption)?.Id),
            RespaldoActivo = respaldoActivo.Checked,
            RespaldoProveedores = string.Join(
                ",",
                ObtenerRespaldoSeleccionados().Select(
                    proveedor => ((int)proveedor).ToString(CultureInfo.InvariantCulture)))
        };
    }

    private static bool MismoEstado(EstadoControlesVoz actual, EstadoControlesVoz guardado) =>
        actual.Volumen == guardado.Volumen &&
        actual.AntiguedadMaxima == guardado.AntiguedadMaxima &&
        actual.AudioHaySeleccion == guardado.AudioHaySeleccion &&
        actual.AudioNumero == guardado.AudioNumero &&
        string.Equals(actual.AudioNombre, guardado.AudioNombre, StringComparison.OrdinalIgnoreCase) &&
        actual.MicrofonoHaySeleccion == guardado.MicrofonoHaySeleccion &&
        string.Equals(actual.Microfono, guardado.Microfono, StringComparison.OrdinalIgnoreCase) &&
        actual.PttActivo == guardado.PttActivo &&
        string.Equals(actual.PttTecla, guardado.PttTecla, StringComparison.Ordinal) &&
        actual.AiSttEnabled == guardado.AiSttEnabled &&
        actual.AiVoiceToAiEnabled == guardado.AiVoiceToAiEnabled &&
        string.Equals(actual.AiSttBaseUrl, guardado.AiSttBaseUrl, StringComparison.Ordinal) &&
        string.Equals(actual.AiSttModel, guardado.AiSttModel, StringComparison.Ordinal) &&
        string.Equals(actual.AiSttLanguage, guardado.AiSttLanguage, StringComparison.Ordinal) &&
        string.Equals(actual.AiSttPrompt, guardado.AiSttPrompt, StringComparison.Ordinal) &&
        string.Equals(actual.AiSttApiKey, guardado.AiSttApiKey, StringComparison.Ordinal) &&
        actual.AiSttMaxAudioSeconds == guardado.AiSttMaxAudioSeconds &&
        actual.AiSttSilenceThresholdDb == guardado.AiSttSilenceThresholdDb &&
        actual.AiSttMinVoiceMs == guardado.AiSttMinVoiceMs &&
        actual.Proveedor == guardado.Proveedor &&
        string.Equals(actual.AwsRegion, guardado.AwsRegion, StringComparison.OrdinalIgnoreCase) &&
        SonMismosIds(actual.AwsVoz, guardado.AwsVoz) &&
        string.Equals(actual.AwsMotor, guardado.AwsMotor, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(actual.AwsAccessKeyId, guardado.AwsAccessKeyId, StringComparison.Ordinal) &&
        string.Equals(actual.AwsSecretAccessKey, guardado.AwsSecretAccessKey, StringComparison.Ordinal) &&
        string.Equals(actual.WindowsVoz, guardado.WindowsVoz, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(actual.FishClaveApi, guardado.FishClaveApi, StringComparison.Ordinal) &&
        string.Equals(actual.FishVoz, guardado.FishVoz, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(actual.FishModelo, guardado.FishModelo, StringComparison.OrdinalIgnoreCase) &&
        actual.FishVelocidad == guardado.FishVelocidad &&
        string.Equals(actual.ElevenLabsClaveApi, guardado.ElevenLabsClaveApi, StringComparison.Ordinal) &&
        string.Equals(actual.ElevenLabsVoz, guardado.ElevenLabsVoz, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(actual.ElevenLabsModelo, guardado.ElevenLabsModelo, StringComparison.OrdinalIgnoreCase) &&
        actual.ElevenLabsEstabilidad == guardado.ElevenLabsEstabilidad &&
        actual.ElevenLabsSimilitud == guardado.ElevenLabsSimilitud &&
        actual.ElevenLabsEstilo == guardado.ElevenLabsEstilo &&
        actual.ElevenLabsVelocidad == guardado.ElevenLabsVelocidad &&
        actual.ElevenLabsRefuerzo == guardado.ElevenLabsRefuerzo &&
        string.Equals(actual.TtsMonsterClaveApi, guardado.TtsMonsterClaveApi, StringComparison.Ordinal) &&
        string.Equals(actual.TtsMonsterVoz, guardado.TtsMonsterVoz, StringComparison.OrdinalIgnoreCase) &&
        actual.RespaldoActivo == guardado.RespaldoActivo &&
        string.Equals(actual.RespaldoProveedores, guardado.RespaldoProveedores, StringComparison.Ordinal);

    private void RestaurarComboVoz(
        TtsProvider proveedor, string? clave, ComboBox combo, string id) =>
        SeleccionarVozCloud(proveedor, clave, combo, id, usarPlaceholderSinNombre: false);

    private void RestaurarComboModelo(ComboBox combo, string id)
    {
        CloudTtsModelOption? item = null;
        if (id.Length > 0)
        {
            item = combo.Items.OfType<CloudTtsModelOption>().FirstOrDefault(
                opcion => string.Equals(
                    NormalizarTexto(opcion.Id),
                    id,
                    StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                item = new CloudTtsModelOption(id, id);
                combo.Items.Add(item);
            }
        }

        if (item is null)
            combo.SelectedIndex = -1;
        else
            combo.SelectedItem = item;
        AjustarAnchoDesplegable(combo);
    }

    private void RestaurarRespaldo(string proveedores)
    {
        var guardados = new List<TtsProvider>();
        foreach (var parte in (proveedores ?? "").Split(
                     ',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(
                    parte,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var valor))
            {
                continue;
            }

            var proveedor = (TtsProvider)valor;
            if (!Enum.IsDefined(typeof(TtsProvider), proveedor) || guardados.Contains(proveedor))
                continue;
            guardados.Add(proveedor);
        }

        var ordenados = guardados
            .Concat(ProveedoresRespaldo
                .Select(opcion => opcion.Proveedor)
                .Where(proveedor => !guardados.Contains(proveedor)))
            .Distinct()
            .ToList();

        respaldoProveedores.BeginUpdate();
        try
        {
            respaldoProveedores.Items.Clear();
            foreach (var proveedor in ordenados)
            {
                var opcion = ProveedoresRespaldo.First(item => item.Proveedor == proveedor);
                respaldoProveedores.Items.Add(opcion, guardados.Contains(proveedor));
            }
        }
        finally
        {
            respaldoProveedores.EndUpdate();
        }
    }

    private void AplicarEstadoGuardadoAControles()
    {
        var guardado = estadoGuardado;

        volumen.Value = Math.Clamp(guardado.Volumen, 0, 100);
        antiguedadMaxima.Value = Math.Clamp(guardado.AntiguedadMaxima, 0, 600);

        if (!guardado.AudioHaySeleccion)
        {
            salidaAudio.SelectedIndex = -1;
        }
        else
        {
            var opcionesAudio = salidaAudio.Items
                .OfType<AudioOutputDeviceOption>()
                .ToList();
            var opcionAudio = opcionesAudio.FirstOrDefault(
                opcion =>
                    opcion.DeviceNumber == guardado.AudioNumero &&
                    string.Equals(
                        NormalizarTexto(opcion.Name),
                        guardado.AudioNombre,
                        StringComparison.OrdinalIgnoreCase));
            opcionAudio ??= AudioOutputDeviceService.FindMatchingDevice(
                opcionesAudio,
                guardado.AudioNumero,
                guardado.AudioNombre,
                out _);
            if (opcionAudio is null)
            {
                opcionAudio = new AudioOutputDeviceOption(
                    guardado.AudioNumero,
                    guardado.AudioNombre,
                    guardado.AudioDisplay,
                    guardado.AudioDisponible);
                salidaAudio.Items.Add(opcionAudio);
            }
            salidaAudio.SelectedItem = opcionAudio;
        }
        AjustarAnchoDesplegable(salidaAudio);

        if (!guardado.MicrofonoHaySeleccion)
        {
            microfonoPtt.SelectedIndex = -1;
        }
        else
        {
            var opcionMicrofono = microfonoPtt.Items.OfType<MicrophoneOption>().FirstOrDefault(
                opcion => string.Equals(
                    MicrophoneDevices.NormalizeDeviceName(opcion.DeviceName),
                    guardado.Microfono,
                    StringComparison.OrdinalIgnoreCase));
            if (opcionMicrofono is null)
            {
                opcionMicrofono = new MicrophoneOption(
                    guardado.MicrofonoDisplay,
                    guardado.Microfono,
                    guardado.MicrofonoDisponible);
                microfonoPtt.Items.Add(opcionMicrofono);
            }
            microfonoPtt.SelectedItem = opcionMicrofono;
        }
        AjustarAnchoDesplegable(microfonoPtt);

        pttActivo.Checked = guardado.PttActivo;
        teclaPttPendiente = guardado.PttTecla;
        pttMensaje.Text = "";
        pttMensaje.ForeColor = UiColors.Muted;
        pttEstado.Text = pushToTalk.IsRecording ? "Grabando..." : "Listo";
        guardar.Enabled = true;
        pttElegirTecla.Enabled = true;
        pttElegirTecla.Text = "Elegir tecla";
        ActualizarEtiquetaTeclaPtt();

        aiSttEnabled.Checked = guardado.AiSttEnabled;
        aiVoiceToAiEnabled.Checked = guardado.AiVoiceToAiEnabled;
        aiSttBaseUrl.Text = guardado.AiSttBaseUrl;
        aiSttModel.Text = guardado.AiSttModel;
        aiSttLanguage.Text = guardado.AiSttLanguage;
        aiSttPrompt.Text = guardado.AiSttPrompt;
        aiSttApiKey.Text = guardado.AiSttApiKey;
        aiSttMaxAudioSeconds.Value = Math.Clamp(
            guardado.AiSttMaxAudioSeconds,
            0,
            AppConfig.MaxAiSttAudioSecondsPerDay);
        aiSttSilenceThresholdDb.Value = Math.Clamp(
            guardado.AiSttSilenceThresholdDb,
            (decimal)AppConfig.MinAiSttSilenceThresholdDb,
            (decimal)AppConfig.MaxAiSttSilenceThresholdDb);
        aiSttMinVoiceMs.Value = Math.Clamp(
            guardado.AiSttMinVoiceMs,
            (decimal)AppConfig.MinAiSttMinVoiceMs,
            (decimal)AppConfig.MaxAiSttMinVoiceMs);

        var proveedorOpcion = proveedorVoz.Items.OfType<ProveedorOpcion>().FirstOrDefault(
            opcion => opcion.Proveedor == guardado.Proveedor);
        if (proveedorOpcion is null)
            proveedorVoz.SelectedIndex = -1;
        else
            proveedorVoz.SelectedItem = proveedorOpcion;

        awsAccessKeyId.Text = guardado.AwsAccessKeyId;
        awsSecretAccessKey.Text = guardado.AwsSecretAccessKey;
        RegionOpcion? regionItem = null;
        if (guardado.AwsRegion.Length > 0)
        {
            regionItem = awsRegion.Items.OfType<RegionOpcion>().FirstOrDefault(
                opcion => string.Equals(
                    opcion.Id,
                    guardado.AwsRegion,
                    StringComparison.OrdinalIgnoreCase));
            if (regionItem is null)
            {
                regionItem = new RegionOpcion(guardado.AwsRegion, $"{guardado.AwsRegion} (guardada)");
                awsRegion.Items.Add(regionItem);
            }
        }
        if (regionItem is null)
            awsRegion.SelectedIndex = -1;
        else
            awsRegion.SelectedItem = regionItem;
        AjustarAnchoDesplegable(awsRegion);

        VozPollyOpcion? vozPolly = null;
        if (guardado.AwsVoz.Length > 0)
        {
            vozPolly = awsVoz.Items.OfType<VozPollyOpcion>().FirstOrDefault(
                opcion => SonMismosIds(opcion.Id, guardado.AwsVoz));
            if (vozPolly is null)
            {
                vozPolly = new VozPollyOpcion(guardado.AwsVoz, $"{guardado.AwsVoz} (guardada)", []);
                awsVoz.Items.Add(vozPolly);
            }
        }
        if (vozPolly is null)
            awsVoz.SelectedIndex = -1;
        else
            awsVoz.SelectedItem = vozPolly;
        AjustarAnchoDesplegable(awsVoz);

        if (guardado.AwsMotor.Length == 0)
        {
            awsMotor.SelectedIndex = -1;
        }
        else
        {
            var motor = awsMotor.Items.OfType<string>().FirstOrDefault(
                opcion => string.Equals(
                    opcion,
                    guardado.AwsMotor,
                    StringComparison.OrdinalIgnoreCase));
            if (motor is null)
            {
                motor = guardado.AwsMotor;
                awsMotor.Items.Add(motor);
            }
            awsMotor.SelectedItem = motor;
        }
        AjustarAnchoDesplegable(awsMotor);

        if (guardado.WindowsVoz.Length == 0)
        {
            windowsVoz.SelectedIndex = -1;
        }
        else
        {
            var vozWindows = windowsVoz.Items.OfType<string>().FirstOrDefault(
                opcion => string.Equals(
                    opcion,
                    guardado.WindowsVoz,
                    StringComparison.OrdinalIgnoreCase));
            if (vozWindows is null)
            {
                vozWindows = guardado.WindowsVoz;
                windowsVoz.Items.Add(vozWindows);
            }
            windowsVoz.SelectedItem = vozWindows;
        }
        AjustarAnchoDesplegable(windowsVoz);

        fishClaveApi.Text = guardado.FishClaveApi;
        RestaurarComboVoz(
            TtsProvider.FishAudio, guardado.FishClaveApi, fishVoz, guardado.FishVoz);
        RestaurarComboModelo(fishModelo, guardado.FishModelo);
        fishVelocidad.Value = Math.Clamp(guardado.FishVelocidad, 0.5m, 2m);

        elevenLabsClaveApi.Text = guardado.ElevenLabsClaveApi;
        RestaurarComboVoz(
            TtsProvider.ElevenLabs,
            guardado.ElevenLabsClaveApi,
            elevenLabsVoz,
            guardado.ElevenLabsVoz);
        RestaurarComboModelo(elevenLabsModelo, guardado.ElevenLabsModelo);
        elevenLabsEstabilidad.Value = Math.Clamp(guardado.ElevenLabsEstabilidad, 0m, 1m);
        elevenLabsSimilitud.Value = Math.Clamp(guardado.ElevenLabsSimilitud, 0m, 1m);
        elevenLabsEstilo.Value = Math.Clamp(guardado.ElevenLabsEstilo, 0m, 1m);
        elevenLabsVelocidad.Value = Math.Clamp(guardado.ElevenLabsVelocidad, 0.7m, 1.2m);
        elevenLabsRefuerzoVoz.Checked = guardado.ElevenLabsRefuerzo;

        ttsMonsterClaveApi.Text = guardado.TtsMonsterClaveApi;
        RestaurarComboVoz(
            TtsProvider.TtsMonster,
            guardado.TtsMonsterClaveApi,
            ttsMonsterVoz,
            guardado.TtsMonsterVoz);

        RestaurarRespaldo(guardado.RespaldoProveedores);
        respaldoActivo.Checked = guardado.RespaldoActivo;

        errorAplicacionPtt = false;
        ActualizarPanelProveedor();
        RecalcularPtt();
    }

    private bool Guardar()
    {
        if (Volatile.Read(ref capturaPttEnCurso) != 0)
        {
            EstablecerEstado(
                "No se puede guardar mientras se elige una tecla.",
                UiColors.Warning);
            return false;
        }

        var respaldoProveedoresSeleccionados = ObtenerRespaldoSeleccionados();
        if (respaldoActivo.Checked && respaldoProveedoresSeleccionados.Count == 0)
        {
            EstablecerEstado(
                "Activá al menos un proveedor de respaldo o desactivá el respaldo automático.",
                UiColors.Error);
            return false;
        }

        var proveedorSeleccionado = (proveedorVoz.SelectedItem as ProveedorOpcion)?.Proveedor;
        string? nuevaVozWindows = null;
        if (proveedorSeleccionado == TtsProvider.Windows)
        {
            var seleccionWindows = windowsVoz.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(seleccionWindows))
                seleccionWindows = config.WindowsVoiceName;
            if (string.IsNullOrWhiteSpace(seleccionWindows))
            {
                EstablecerEstado(
                    "Instalá o seleccioná una voz española de Windows.",
                    UiColors.Error);
                return false;
            }
            nuevaVozWindows = seleccionWindows.Trim();
        }
        else
        {
            var seleccionWindows = windowsVoz.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(seleccionWindows))
                nuevaVozWindows = seleccionWindows.Trim();
        }

        var actual = CapturarEstadoControles();
        var guardado = estadoGuardado;

        var audioCambio =
            actual.AudioHaySeleccion != guardado.AudioHaySeleccion ||
            actual.AudioNumero != guardado.AudioNumero ||
            !string.Equals(
                actual.AudioNombre,
                guardado.AudioNombre,
                StringComparison.OrdinalIgnoreCase);
        var numeroSalida = config.AudioOutputDeviceNumber;
        var nombreSalida = config.AudioOutputDeviceName;
        if (audioCambio)
        {
            if (!AudioOutputSelection.TryPrepararGuardado(
                    true,
                    salidaAudio.SelectedItem as AudioOutputDeviceOption,
                    config.AudioOutputDeviceNumber,
                    config.AudioOutputDeviceName,
                    (numero, nombre) => AudioOutputDeviceService.ResolveDeviceNumber(numero, nombre),
                    out numeroSalida,
                    out nombreSalida))
            {
                EstablecerEstado(
                    "La salida de audio elegida no está disponible.",
                    UiColors.Error);
                return false;
            }
        }

        var microfonoCambio =
            actual.MicrofonoHaySeleccion != guardado.MicrofonoHaySeleccion ||
            !string.Equals(
                actual.Microfono,
                guardado.Microfono,
                StringComparison.OrdinalIgnoreCase);
        var microfonoFinal = config.AiPushToTalkDevice;
        if (microfonoCambio)
        {
            if (!MicrophoneSelection.TryPrepareSave(
                    true,
                    microfonoPtt.SelectedItem as MicrophoneOption,
                    config.AiPushToTalkDevice,
                    out microfonoFinal))
            {
                EstablecerEstado(
                    "El micrófono elegido no está disponible.",
                    UiColors.Error);
                return false;
            }
        }

        var volumenAnterior = config.VolumePercent;
        var antiguedadMaximaAnterior = config.VoiceMaxAgeSeconds;
        var proveedorAnterior = config.Provider;
        var regionAnterior = config.AwsRegion;
        var vozAnterior = config.VoiceId;
        var motorAnterior = config.Engine;
        var windowsVoiceAnterior = config.WindowsVoiceName;
        var fishVoiceAnterior = config.FishAudioVoiceId;
        var fishModelAnterior = config.FishAudioModel;
        var fishSpeedAnterior = config.FishAudioSpeed;
        var elevenLabsVoiceAnterior = config.ElevenLabsVoiceId;
        var elevenLabsModelAnterior = config.ElevenLabsModelId;
        var elevenLabsStabilityAnterior = config.ElevenLabsStability;
        var elevenLabsSimilarityAnterior = config.ElevenLabsSimilarity;
        var elevenLabsStyleAnterior = config.ElevenLabsStyle;
        var elevenLabsSpeedAnterior = config.ElevenLabsSpeed;
        var elevenLabsSpeakerBoostAnterior = config.ElevenLabsSpeakerBoost;
        var ttsMonsterVoiceAnterior = config.TtsMonsterVoiceId;
        var respaldoActivoAnterior = config.TtsFallbackEnabled;
        var respaldoProveedoresAnteriores =
            new List<TtsProvider>(config.TtsFallbackProviders ?? []);
        var accessKeyAnterior = secret.AccessKeyId;
        var secretKeyAnterior = secret.SecretAccessKey;
        var fishKeyAnterior = secret.FishAudioApiKey;
        var elevenLabsKeyAnterior = secret.ElevenLabsApiKey;
        var ttsMonsterKeyAnterior = secret.TtsMonsterApiKey;
        var numeroSalidaAnterior = config.AudioOutputDeviceNumber;
        var nombreSalidaAnterior = config.AudioOutputDeviceName;
        var microfonoAnterior = config.AiPushToTalkDevice;
        var pttActivoAnterior = config.AiPushToTalkEnabled;
        var teclaPttAnterior = config.AiPushToTalkKey;
        var aiSttEnabledAnterior = config.AiSttEnabled;
        var aiVoiceToAiEnabledAnterior = config.AiVoiceToAiEnabled;
        var aiSttBaseUrlAnterior = config.AiSttBaseUrl;
        var aiSttModelAnterior = config.AiSttModel;
        var aiSttLanguageAnterior = config.AiSttLanguage;
        var aiSttPromptAnterior = config.AiSttPrompt;
        var aiSttMaxAudioSecondsAnterior = config.AiSttMaxAudioSecondsPerDay;
        var aiSttSilenceThresholdDbAnterior = config.AiSttSilenceThresholdDb;
        var aiSttMinVoiceMsAnterior = config.AiSttMinVoiceMs;
        var aiSttApiKeyAnterior = secret.AiSttApiKey;

        if (actual.Volumen != guardado.Volumen)
            config.VolumePercent = actual.Volumen;
        if (actual.AntiguedadMaxima != guardado.AntiguedadMaxima)
            config.VoiceMaxAgeSeconds = actual.AntiguedadMaxima;

        if (audioCambio)
        {
            config.AudioOutputDeviceNumber = numeroSalida;
            config.AudioOutputDeviceName = nombreSalida;
        }
        if (microfonoCambio)
            config.AiPushToTalkDevice = microfonoFinal;

        if (actual.PttActivo != guardado.PttActivo)
            config.AiPushToTalkEnabled = actual.PttActivo;
        if (!string.Equals(actual.PttTecla, guardado.PttTecla, StringComparison.Ordinal))
            config.AiPushToTalkKey = actual.PttTecla;

        if (actual.AiSttEnabled != guardado.AiSttEnabled)
            config.AiSttEnabled = actual.AiSttEnabled;
        if (actual.AiVoiceToAiEnabled != guardado.AiVoiceToAiEnabled)
            config.AiVoiceToAiEnabled = actual.AiVoiceToAiEnabled;
        if (!string.Equals(actual.AiSttBaseUrl, guardado.AiSttBaseUrl, StringComparison.Ordinal))
        {
            config.AiSttBaseUrl = actual.AiSttBaseUrl.Length == 0
                ? AppConfig.DefaultAiSttBaseUrl
                : actual.AiSttBaseUrl;
        }
        if (!string.Equals(actual.AiSttModel, guardado.AiSttModel, StringComparison.Ordinal))
        {
            config.AiSttModel = actual.AiSttModel.Length == 0
                ? AppConfig.DefaultAiSttModel
                : actual.AiSttModel;
        }
        if (!string.Equals(actual.AiSttLanguage, guardado.AiSttLanguage, StringComparison.Ordinal))
        {
            config.AiSttLanguage = actual.AiSttLanguage.Length == 0
                ? AppConfig.DefaultAiSttLanguage
                : actual.AiSttLanguage;
        }
        if (!string.Equals(actual.AiSttPrompt, guardado.AiSttPrompt, StringComparison.Ordinal))
            config.AiSttPrompt = actual.AiSttPrompt;
        if (actual.AiSttMaxAudioSeconds != guardado.AiSttMaxAudioSeconds)
            config.AiSttMaxAudioSecondsPerDay = actual.AiSttMaxAudioSeconds;
        if (actual.AiSttSilenceThresholdDb != guardado.AiSttSilenceThresholdDb)
            config.AiSttSilenceThresholdDb = (double)actual.AiSttSilenceThresholdDb;
        if (actual.AiSttMinVoiceMs != guardado.AiSttMinVoiceMs)
            config.AiSttMinVoiceMs = actual.AiSttMinVoiceMs;

        var clavesCambiaron = false;
        if (!string.Equals(actual.AiSttApiKey, guardado.AiSttApiKey, StringComparison.Ordinal))
        {
            secret.AiSttApiKey = actual.AiSttApiKey;
            clavesCambiaron = true;
        }

        if (actual.Proveedor.HasValue && actual.Proveedor != guardado.Proveedor)
            config.Provider = actual.Proveedor.Value;

        if (!string.Equals(actual.AwsRegion, guardado.AwsRegion, StringComparison.OrdinalIgnoreCase) &&
            actual.AwsRegion.Length > 0)
        {
            config.AwsRegion = actual.AwsRegion;
        }
        if (!SonMismosIds(actual.AwsVoz, guardado.AwsVoz) && actual.AwsVoz.Length > 0)
            config.VoiceId = actual.AwsVoz;
        if (!string.Equals(actual.AwsMotor, guardado.AwsMotor, StringComparison.OrdinalIgnoreCase) &&
            actual.AwsMotor.Length > 0)
        {
            config.Engine = actual.AwsMotor;
        }
        if (!string.Equals(actual.AwsAccessKeyId, guardado.AwsAccessKeyId, StringComparison.Ordinal))
        {
            secret.AccessKeyId = actual.AwsAccessKeyId;
            clavesCambiaron = true;
        }
        if (!string.Equals(actual.AwsSecretAccessKey, guardado.AwsSecretAccessKey, StringComparison.Ordinal))
        {
            secret.SecretAccessKey = actual.AwsSecretAccessKey;
            clavesCambiaron = true;
        }

        if (nuevaVozWindows is not null &&
            !string.Equals(nuevaVozWindows, guardado.WindowsVoz, StringComparison.OrdinalIgnoreCase))
        {
            config.WindowsVoiceName = nuevaVozWindows;
        }

        if (!string.Equals(actual.FishClaveApi, guardado.FishClaveApi, StringComparison.Ordinal))
        {
            secret.FishAudioApiKey = actual.FishClaveApi;
            clavesCambiaron = true;
        }
        if (!string.Equals(actual.FishVoz, guardado.FishVoz, StringComparison.OrdinalIgnoreCase) &&
            actual.FishVoz.Length > 0)
        {
            config.FishAudioVoiceId = actual.FishVoz;
        }
        if (!string.Equals(actual.FishModelo, guardado.FishModelo, StringComparison.OrdinalIgnoreCase) &&
            actual.FishModelo.Length > 0)
        {
            config.FishAudioModel = actual.FishModelo;
        }
        if (actual.FishVelocidad != guardado.FishVelocidad)
            config.FishAudioSpeed = actual.FishVelocidad;

        if (!string.Equals(actual.ElevenLabsClaveApi, guardado.ElevenLabsClaveApi, StringComparison.Ordinal))
        {
            secret.ElevenLabsApiKey = actual.ElevenLabsClaveApi;
            clavesCambiaron = true;
        }
        if (!string.Equals(actual.ElevenLabsVoz, guardado.ElevenLabsVoz, StringComparison.OrdinalIgnoreCase) &&
            actual.ElevenLabsVoz.Length > 0)
        {
            config.ElevenLabsVoiceId = actual.ElevenLabsVoz;
        }
        if (!string.Equals(actual.ElevenLabsModelo, guardado.ElevenLabsModelo, StringComparison.OrdinalIgnoreCase) &&
            actual.ElevenLabsModelo.Length > 0)
        {
            config.ElevenLabsModelId = actual.ElevenLabsModelo;
        }
        if (actual.ElevenLabsEstabilidad != guardado.ElevenLabsEstabilidad)
            config.ElevenLabsStability = actual.ElevenLabsEstabilidad;
        if (actual.ElevenLabsSimilitud != guardado.ElevenLabsSimilitud)
            config.ElevenLabsSimilarity = actual.ElevenLabsSimilitud;
        if (actual.ElevenLabsEstilo != guardado.ElevenLabsEstilo)
            config.ElevenLabsStyle = actual.ElevenLabsEstilo;
        if (actual.ElevenLabsVelocidad != guardado.ElevenLabsVelocidad)
            config.ElevenLabsSpeed = actual.ElevenLabsVelocidad;
        if (actual.ElevenLabsRefuerzo != guardado.ElevenLabsRefuerzo)
            config.ElevenLabsSpeakerBoost = actual.ElevenLabsRefuerzo;

        if (!string.Equals(actual.TtsMonsterClaveApi, guardado.TtsMonsterClaveApi, StringComparison.Ordinal))
        {
            secret.TtsMonsterApiKey = actual.TtsMonsterClaveApi;
            clavesCambiaron = true;
        }
        if (!string.Equals(actual.TtsMonsterVoz, guardado.TtsMonsterVoz, StringComparison.OrdinalIgnoreCase) &&
            actual.TtsMonsterVoz.Length > 0)
        {
            config.TtsMonsterVoiceId = actual.TtsMonsterVoz;
        }

        if (actual.RespaldoActivo != guardado.RespaldoActivo)
            config.TtsFallbackEnabled = actual.RespaldoActivo;
        if (!string.Equals(actual.RespaldoProveedores, guardado.RespaldoProveedores, StringComparison.Ordinal))
        {
            config.TtsFallbackProviders =
                new List<TtsProvider>(respaldoProveedoresSeleccionados);
        }

        var candidatoVoces = AppConfig.CopiarVocesCloudPorClave(vocesCloudPorClave);
        var candidatoNombres = AppConfig.CopiarNombresVocesCloudPorClave(
            nombresVocesCloudPorClave);
        AppConfig.RegistrarVozCloud(
            candidatoVoces, TtsProvider.FishAudio, secret.FishAudioApiKey, config.FishAudioVoiceId);
        AppConfig.RegistrarVozCloud(
            candidatoVoces, TtsProvider.ElevenLabs, secret.ElevenLabsApiKey, config.ElevenLabsVoiceId);
        AppConfig.RegistrarVozCloud(
            candidatoVoces, TtsProvider.TtsMonster, secret.TtsMonsterApiKey, config.TtsMonsterVoiceId);
        AppConfig.RegistrarNombreVozCloud(
            candidatoNombres,
            candidatoVoces,
            TtsProvider.FishAudio,
            secret.FishAudioApiKey,
            config.FishAudioVoiceId,
            ObtenerNombreVozSeleccionada(fishVoz, config.FishAudioVoiceId));
        AppConfig.RegistrarNombreVozCloud(
            candidatoNombres,
            candidatoVoces,
            TtsProvider.ElevenLabs,
            secret.ElevenLabsApiKey,
            config.ElevenLabsVoiceId,
            ObtenerNombreVozSeleccionada(elevenLabsVoz, config.ElevenLabsVoiceId));
        AppConfig.RegistrarNombreVozCloud(
            candidatoNombres,
            candidatoVoces,
            TtsProvider.TtsMonster,
            secret.TtsMonsterApiKey,
            config.TtsMonsterVoiceId,
            ObtenerNombreVozSeleccionada(ttsMonsterVoz, config.TtsMonsterVoiceId));
        config.VocesCloudPorClave = candidatoVoces;
        config.NombresVocesCloudPorClave = candidatoNombres;

        var intentoGuardarSecret = false;
        try
        {
            if (clavesCambiaron)
            {
                intentoGuardarSecret = true;
                guardarSecret(secret);
            }
            guardarConfig();
        }
        catch (Exception ex)
        {
            config.VolumePercent = volumenAnterior;
            config.VoiceMaxAgeSeconds = antiguedadMaximaAnterior;
            config.AudioOutputDeviceNumber = numeroSalidaAnterior;
            config.AudioOutputDeviceName = nombreSalidaAnterior;
            config.AiPushToTalkDevice = microfonoAnterior;
            config.AiPushToTalkEnabled = pttActivoAnterior;
            config.AiPushToTalkKey = teclaPttAnterior;
            config.AiSttEnabled = aiSttEnabledAnterior;
            config.AiVoiceToAiEnabled = aiVoiceToAiEnabledAnterior;
            config.AiSttBaseUrl = aiSttBaseUrlAnterior;
            config.AiSttModel = aiSttModelAnterior;
            config.AiSttLanguage = aiSttLanguageAnterior;
            config.AiSttPrompt = aiSttPromptAnterior;
            config.AiSttMaxAudioSecondsPerDay = aiSttMaxAudioSecondsAnterior;
            config.AiSttSilenceThresholdDb = aiSttSilenceThresholdDbAnterior;
            config.AiSttMinVoiceMs = aiSttMinVoiceMsAnterior;
            config.Provider = proveedorAnterior;
            config.AwsRegion = regionAnterior;
            config.VoiceId = vozAnterior;
            config.Engine = motorAnterior;
            config.WindowsVoiceName = windowsVoiceAnterior;
            config.FishAudioVoiceId = fishVoiceAnterior;
            config.FishAudioModel = fishModelAnterior;
            config.FishAudioSpeed = fishSpeedAnterior;
            config.ElevenLabsVoiceId = elevenLabsVoiceAnterior;
            config.ElevenLabsModelId = elevenLabsModelAnterior;
            config.ElevenLabsStability = elevenLabsStabilityAnterior;
            config.ElevenLabsSimilarity = elevenLabsSimilarityAnterior;
            config.ElevenLabsStyle = elevenLabsStyleAnterior;
            config.ElevenLabsSpeed = elevenLabsSpeedAnterior;
            config.ElevenLabsSpeakerBoost = elevenLabsSpeakerBoostAnterior;
            config.TtsMonsterVoiceId = ttsMonsterVoiceAnterior;
            config.VocesCloudPorClave =
                AppConfig.CopiarVocesCloudPorClave(vocesCloudPorClave);
            config.NombresVocesCloudPorClave =
                AppConfig.CopiarNombresVocesCloudPorClave(nombresVocesCloudPorClave);
            config.TtsFallbackEnabled = respaldoActivoAnterior;
            config.TtsFallbackProviders =
                new List<TtsProvider>(respaldoProveedoresAnteriores);
            secret.AccessKeyId = accessKeyAnterior;
            secret.SecretAccessKey = secretKeyAnterior;
            secret.FishAudioApiKey = fishKeyAnterior;
            secret.ElevenLabsApiKey = elevenLabsKeyAnterior;
            secret.TtsMonsterApiKey = ttsMonsterKeyAnterior;
            secret.AiSttApiKey = aiSttApiKeyAnterior;

            if (intentoGuardarSecret)
            {
                try
                {
                    guardarSecret(secret);
                }
                catch (Exception rollbackEx)
                {
                    logger?.Log("VOZ_ROLLBACK_SECRETO", rollbackEx.GetType().Name);
                }
            }

            logger?.Log("VOZ_GUARDAR", ex.GetType().Name);
            EstablecerEstado(
                "No se pudo guardar la configuración.",
                UiColors.Error);
            return false;
        }

        vocesCloudPorClave = AppConfig.CopiarVocesCloudPorClave(candidatoVoces);
        nombresVocesCloudPorClave = AppConfig.CopiarNombresVocesCloudPorClave(candidatoNombres);
        asignandoClavesPorCodigo = true;
        try
        {
            awsAccessKeyId.Text = secret.AccessKeyId;
            awsSecretAccessKey.Text = secret.SecretAccessKey;
            fishClaveApi.Text = secret.FishAudioApiKey;
            elevenLabsClaveApi.Text = secret.ElevenLabsApiKey;
            ttsMonsterClaveApi.Text = secret.TtsMonsterApiKey;
            aiSttApiKey.Text = secret.AiSttApiKey;
        }
        finally
        {
            asignandoClavesPorCodigo = false;
        }
        aiSttBaseUrl.Text = config.AiSttBaseUrl;
        aiSttModel.Text = config.AiSttModel;
        aiSttLanguage.Text = config.AiSttLanguage;
        aiSttPrompt.Text = config.AiSttPrompt;
        teclaPttPendiente = PushToTalkKey.Normalize(config.AiPushToTalkKey);
        ActualizarEtiquetaTeclaPtt();
        errorAplicacionPtt = false;
        estadoGuardado = CapturarEstadoControles();

        try
        {
            pushToTalk.ApplyConfiguration(new PushToTalkConfiguration(
                config.AiPushToTalkEnabled,
                config.AiPushToTalkKey,
                config.AiPushToTalkDevice));
        }
        catch (Exception ex)
        {
            logger?.Log("VOZ_PTT_APLICAR", ex.GetType().Name);
            errorAplicacionPtt = true;
            EstablecerEstado(
                "Guardado, pero no se pudo aplicar el push-to-talk.",
                UiColors.Warning);
            return true;
        }

        if (errorAplicacionPtt)
        {
            EstablecerEstado(
                "Guardado, pero no se pudo aplicar el push-to-talk.",
                UiColors.Warning);
            return true;
        }

        EstablecerEstado("Guardado", UiColors.Success);
        return true;
    }
}

