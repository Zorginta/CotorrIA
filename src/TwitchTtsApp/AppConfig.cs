using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Voice;

namespace TwitchTtsApp;

public enum TtsProvider
{
    AmazonPolly = 0,
    Windows = 1,
    FishAudio = 2,
    ElevenLabs = 3,
    TtsMonster = 4
}

public enum AiResponseMode
{
    CommandOnly,
    AllChat
}

public sealed class AiResponseModeConverter : JsonConverter<AiResponseMode>
{
    public override AiResponseMode Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString();
            return Enum.TryParse<AiResponseMode>(text, ignoreCase: true, out var mode) &&
                   Enum.IsDefined(mode)
                ? mode
                : AiResponseMode.CommandOnly;
        }
        if (reader.TokenType == JsonTokenType.Number &&
            reader.TryGetInt32(out var number) &&
            Enum.IsDefined(typeof(AiResponseMode), number))
            return (AiResponseMode)number;
        return AiResponseMode.CommandOnly;
    }

    public override void Write(
        Utf8JsonWriter writer,
        AiResponseMode value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value == AiResponseMode.AllChat
            ? nameof(AiResponseMode.AllChat)
            : nameof(AiResponseMode.CommandOnly));
}

public sealed class AppConfig
{
    public const string DefaultTwitchClientId = "w66gccyvurgqlfpjsd2hjmdrivcawj";
    public const string DefaultAiSttBaseUrl = "https://api.groq.com/openai/v1";
    public const string DefaultAiSttModel = "whisper-large-v3-turbo";
    public const string DefaultAiSttLanguage = "es";
    public const int MaxAiSttPromptLength = 200;
    public const int DefaultAiSttMaxAudioSecondsPerDay = 20000;
    public const int MaxAiSttAudioSecondsPerDay = 28800;
    public const double DefaultAiSttSilenceThresholdDb = -40;
    public const double MinAiSttSilenceThresholdDb = -80;
    public const double MaxAiSttSilenceThresholdDb = -10;
    public const int DefaultAiSttMinVoiceMs = 200;
    public const int MinAiSttMinVoiceMs = 0;
    public const int MaxAiSttMinVoiceMs = 5000;

    public enum RewardCooldownMode
    {
        None,
        PerUser,
        Global
    }

    public string TwitchChannel { get; set; } = "";
    public string TwitchClientId { get; set; } = DefaultTwitchClientId;
    public bool TwitchChannelPointsEnabled { get; set; }
    public string TwitchTtsRewardId { get; set; } = "";
    public string TwitchTtsRewardTitle { get; set; } = "TTS";
    public int TwitchTtsRewardCost { get; set; } = 100;
    public RewardCooldownMode TwitchTtsRewardCooldownMode { get; set; }
    public int TwitchTtsRewardCooldownSeconds { get; set; } = 60;
    public string Command { get; set; } = "!tts";
    public int CooldownSeconds { get; set; } = 20;
    public int MaxCharacters { get; set; } = 200;
    public const int DefaultVoiceMaxAgeSeconds = 45;
    public int VoiceMaxAgeSeconds { get; set; } = DefaultVoiceMaxAgeSeconds;
    public TtsProvider Provider { get; set; } = TtsProvider.AmazonPolly;
    public string AwsRegion { get; set; } = "us-east-1";
    public string VoiceId { get; set; } = "Mia";
    public string Engine { get; set; } = "standard";
    public string WindowsVoiceName { get; set; } = "";
    public string FishAudioVoiceId { get; set; } = "";
    public string FishAudioModel { get; set; } = "s3-pro-free";
    public decimal FishAudioSpeed { get; set; } = 1m;
    public string ElevenLabsVoiceId { get; set; } = "";
    public string ElevenLabsModelId { get; set; } = "eleven_multilingual_v2";
    public decimal ElevenLabsStability { get; set; } = 0.5m;
    public decimal ElevenLabsSimilarity { get; set; } = 0.75m;
    public decimal ElevenLabsStyle { get; set; }
    public decimal ElevenLabsSpeed { get; set; } = 1m;
    public bool ElevenLabsSpeakerBoost { get; set; } = true;
    public string TtsMonsterVoiceId { get; set; } = "";
    private Dictionary<string, string> vocesCloudPorClave = new();
    public Dictionary<string, string> VocesCloudPorClave
    {
        get => vocesCloudPorClave ??= new();
        set => vocesCloudPorClave = value ?? new();
    }
    private Dictionary<string, string> nombresVocesCloudPorClave = new();
    public Dictionary<string, string> NombresVocesCloudPorClave
    {
        get => nombresVocesCloudPorClave ??= new();
        set => nombresVocesCloudPorClave = value ?? new();
    }
    public bool TtsFallbackEnabled { get; set; }
    public List<TtsProvider> TtsFallbackProviders { get; set; } = [];
    public int VolumePercent { get; set; } = 80;
    public int AudioOutputDeviceNumber { get; set; } = -1;
    public string AudioOutputDeviceName { get; set; } = "";
    public int WindowWidth { get; set; } = 980;
    public int WindowHeight { get; set; } = 720;
    public bool UseDarkTheme { get; set; }
    public Dictionary<string, long> ProviderMonthlyCharacterLimits { get; set; } = new();
    public bool LocalPlayback { get; set; } = true;
    public bool ObsSource { get; set; } = true;
    public int Port { get; set; } = 5782;
    public List<string> BlockedWords { get; set; } = [];
    public List<string> BlockedUsers { get; set; } = [];
    public List<string> IgnoredBots { get; set; } = ["nightbot", "streamelements"];
    public string AiPrimaryBaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string AiPrimaryModel { get; set; } = "";
    public string AiPrimaryReasoningEffort { get; set; } = "";
    public string AiFallbackBaseUrl { get; set; } = "https://openrouter.ai/api/v1";
    public string AiFallbackModel { get; set; } = "";
    public string AiFallbackReasoningEffort { get; set; } = "";
    public string AiErrorPhrase { get; set; } = "Perdón, se me trabó el cerebro. Probá de nuevo en un rato.";
    public int AiMaxPerMinute { get; set; } = 6;
    public int AiMaxPerDay { get; set; } = 300;
    public int AiMaxPerUserPerDay { get; set; } = 20;
    public int AiMemoryExchanges { get; set; } = 3;
    public double AiTemperature { get; set; } = 0.9;
    public int AiMaxTokens { get; set; } = 150;
    public const string DefaultAiPersonality =
        "Sos un bot amigable del chat de un streamer. Respondés de forma clara, breve y respetuosa.";
    public string AiPersonality { get; set; } = DefaultAiPersonality;
    public string AiTrigger { get; set; } = AiTriggerValidator.Default;
    [JsonConverter(typeof(AiResponseModeConverter))]
    public AiResponseMode AiResponseMode { get; set; } = AiResponseMode.CommandOnly;
    public int AiMinMessageLength { get; set; }
    public int AiMinIntervalSeconds { get; set; }
    public string AiUserNotes { get; set; } = "";
    public bool AiChatNoticesEnabled { get; set; }
    public const string DefaultAiCooldownNoticeText =
        "{usuario}, esperá {segundos} s para volver a usar !ia";
    public string AiCooldownNoticeText { get; set; } = DefaultAiCooldownNoticeText;
    public const string DefaultAiDailyLimitNoticeText =
        "{usuario}, llegaste al límite diario de usos de la IA";
    public string AiDailyLimitNoticeText { get; set; } = DefaultAiDailyLimitNoticeText;
    public bool AiForgetNoticeEnabled { get; set; } = true;
    public const string DefaultAiForgetNoticeText =
        "{usuario}, listo, borré lo que recordaba de vos.";
    public string AiForgetNoticeText { get; set; } = DefaultAiForgetNoticeText;
    public bool AiPushToTalkEnabled { get; set; }
    public string AiPushToTalkKey { get; set; } = PushToTalkKey.Default;
    public string AiPushToTalkDevice { get; set; } = "";
    public bool AiSttEnabled { get; set; }
    public bool AiVoiceToAiEnabled { get; set; }
    public string AiSttBaseUrl { get; set; } = DefaultAiSttBaseUrl;
    public string AiSttModel { get; set; } = DefaultAiSttModel;
    public string AiSttLanguage { get; set; } = DefaultAiSttLanguage;
    public string AiSttPrompt { get; set; } = "";
    public int AiSttMaxAudioSecondsPerDay { get; set; } = DefaultAiSttMaxAudioSecondsPerDay;
    public double AiSttSilenceThresholdDb { get; set; } = DefaultAiSttSilenceThresholdDb;
    public int AiSttMinVoiceMs { get; set; } = DefaultAiSttMinVoiceMs;

    public sealed class AwsSecret
    {
        public string AccessKeyId { get; set; } = "";
        public string SecretAccessKey { get; set; } = "";
        public string TwitchAccessToken { get; set; } = "";
        public string TwitchRefreshToken { get; set; } = "";
        public string TwitchUsername { get; set; } = "";
        public string KickRelayToken { get; set; } = "";
        public string KickRelayChannelId { get; set; } = "";
        public string KickRelayUsername { get; set; } = "";
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? LegacyProperties { get; set; }
        public string FishAudioApiKey { get; set; } = "";
        public string ElevenLabsApiKey { get; set; } = "";
        public string TtsMonsterApiKey { get; set; } = "";
        public string AiPrimaryApiKey { get; set; } = "";
        public string AiFallbackApiKey { get; set; } = "";
        public Dictionary<string, string> AiPrimaryProviderKeys { get; set; } = new();
        public Dictionary<string, string> AiFallbackProviderKeys { get; set; } = new();
        public string AiSttApiKey { get; set; } = "";
    }

    public const string MigrationMarkerName = "migracion-bardeador.ok";
    public const string MigrationFailedMessage =
        "No se pudieron copiar los datos. Cerrá otras versiones de la app y volvé a abrirla.";
    private static readonly string[] CarpetasExcluidasMigracion = ["logs", "cache", "tmp"];

    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CotorrIA");
    public static string ConfigPath => Path.Combine(ConfigDirectory, "config.json");
    public static string SecretPath => Path.Combine(ConfigDirectory, "aws.protected");
    public static string CacheDirectory => Path.Combine(ConfigDirectory, "cache");
    public static string UsagePath => Path.Combine(ConfigDirectory, "usage.json");
    public static string SttUsagePath => Path.Combine(ConfigDirectory, "stt_usage.json");

    public static AppConfig Load()
    {
        if (!CopiarDatosDeBardeadorSiFaltan())
            throw new MigracionDatosIncompletaException();
        MigrateLegacyData();
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(CacheDirectory);
        if (!File.Exists(ConfigPath))
            return new AppConfig();
        var config = JsonSerializer.Deserialize<AppConfig>(
            File.ReadAllText(ConfigPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new AppConfig();
        if (string.IsNullOrWhiteSpace(config.TwitchClientId))
            config.TwitchClientId = DefaultTwitchClientId;
        config.AiTemperature = double.IsNaN(config.AiTemperature)
            ? 0.9
            : Math.Clamp(config.AiTemperature, 0.0, 2.0);
        config.AiMaxTokens = Math.Clamp(config.AiMaxTokens, 20, 1000);
        config.VoiceMaxAgeSeconds = NormalizeVoiceMaxAgeSeconds(config.VoiceMaxAgeSeconds);
        config.AiMinMessageLength = Math.Clamp(config.AiMinMessageLength, 0, 50);
        config.AiMinIntervalSeconds = Math.Clamp(config.AiMinIntervalSeconds, 0, 600);
        config.AiTrigger = AiTriggerValidator.Normalize(config.AiTrigger);
        config.AiPushToTalkKey = PushToTalkKey.Normalize(config.AiPushToTalkKey);
        if (string.IsNullOrWhiteSpace(config.AiSttBaseUrl))
            config.AiSttBaseUrl = DefaultAiSttBaseUrl;
        if (string.IsNullOrWhiteSpace(config.AiSttModel))
            config.AiSttModel = DefaultAiSttModel;
        if (string.IsNullOrWhiteSpace(config.AiSttLanguage))
            config.AiSttLanguage = DefaultAiSttLanguage;
        config.AiSttPrompt = NormalizeAiSttPrompt(config.AiSttPrompt);
        config.AiSttMaxAudioSecondsPerDay = Math.Clamp(
            config.AiSttMaxAudioSecondsPerDay, 0, MaxAiSttAudioSecondsPerDay);
        config.AiSttSilenceThresholdDb = double.IsNaN(config.AiSttSilenceThresholdDb)
            ? DefaultAiSttSilenceThresholdDb
            : Math.Clamp(config.AiSttSilenceThresholdDb,
                MinAiSttSilenceThresholdDb, MaxAiSttSilenceThresholdDb);
        config.AiSttMinVoiceMs = Math.Clamp(config.AiSttMinVoiceMs,
            MinAiSttMinVoiceMs, MaxAiSttMinVoiceMs);
        // Fish Audio reemplazó s2.1-pro-free por s3-pro-free.
        if (string.Equals(config.FishAudioModel, "s2.1-pro-free", StringComparison.OrdinalIgnoreCase))
            config.FishAudioModel = "s3-pro-free";
        return config;
    }

    public static int NormalizeVoiceMaxAgeSeconds(int value) => Math.Clamp(value, 0, 600);

    public static bool UsaMemoriaVozPorClave(TtsProvider proveedor) =>
        proveedor is TtsProvider.FishAudio or TtsProvider.ElevenLabs or TtsProvider.TtsMonster;

    public static string? HuellaClaveVozCloud(TtsProvider proveedor, string? clave)
    {
        if (!UsaMemoriaVozPorClave(proveedor))
            return null;
        var recortada = (clave ?? "").Trim();
        if (recortada.Length == 0)
            return null;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{proveedor}\0{recortada}"));
        return Convert.ToHexString(hash);
    }

    public static string? CrearClaveVozCloud(TtsProvider proveedor, string? clave)
    {
        var huella = HuellaClaveVozCloud(proveedor, clave);
        return huella is null ? null : $"{proveedor}:{huella}";
    }

    public static Dictionary<string, string> CopiarVocesCloudPorClave(
        IReadOnlyDictionary<string, string>? origen)
    {
        var copia = new Dictionary<string, string>(StringComparer.Ordinal);
        if (origen is null)
            return copia;
        foreach (var par in origen)
        {
            if (string.IsNullOrWhiteSpace(par.Key) || string.IsNullOrWhiteSpace(par.Value))
                continue;
            copia[par.Key] = par.Value.Trim();
        }
        return copia;
    }

    public static void RegistrarVozCloud(
        Dictionary<string, string>? destino,
        TtsProvider proveedor,
        string? clave,
        string? voz)
    {
        if (destino is null)
            return;
        var claveVoz = CrearClaveVozCloud(proveedor, clave);
        var vozId = (voz ?? "").Trim();
        if (claveVoz is null || vozId.Length == 0)
            return;
        destino[claveVoz] = vozId;
    }

    public static string? ConsultarVozCloud(
        IReadOnlyDictionary<string, string>? mapa,
        TtsProvider proveedor,
        string? clave)
    {
        var claveVoz = CrearClaveVozCloud(proveedor, clave);
        if (claveVoz is null || mapa is null || !mapa.TryGetValue(claveVoz, out var voz))
            return null;
        var vozId = (voz ?? "").Trim();
        return vozId.Length > 0 ? vozId : null;
    }

    public static Dictionary<string, string> CopiarNombresVocesCloudPorClave(
        IReadOnlyDictionary<string, string>? origen)
    {
        var copia = new Dictionary<string, string>(StringComparer.Ordinal);
        if (origen is null)
            return copia;
        foreach (var par in origen)
        {
            if (string.IsNullOrWhiteSpace(par.Key) || string.IsNullOrWhiteSpace(par.Value))
                continue;
            copia[par.Key] = par.Value.Trim();
        }
        return copia;
    }

    public static bool EsNombreVozCloudValido(string? nombre, string? voz)
    {
        var nombreVoz = (nombre ?? "").Trim();
        var vozId = (voz ?? "").Trim();
        if (nombreVoz.Length == 0 || vozId.Length == 0)
            return false;
        if (string.Equals(nombreVoz, vozId, StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(nombreVoz, $"{vozId} (guardada)", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(nombreVoz, $"{vozId} (actual)", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    public static void RegistrarNombreVozCloud(
        Dictionary<string, string>? destino,
        IReadOnlyDictionary<string, string>? voces,
        TtsProvider proveedor,
        string? clave,
        string? voz,
        string? nombre)
    {
        if (destino is null)
            return;
        var claveVoz = CrearClaveVozCloud(proveedor, clave);
        if (claveVoz is null)
            return;
        var vozId = (voz ?? "").Trim();
        if (vozId.Length == 0 ||
            !EsNombreVozCloudValido(nombre, vozId) ||
            voces is null ||
            !voces.TryGetValue(claveVoz, out var vozRegistrada) ||
            !string.Equals((vozRegistrada ?? "").Trim(), vozId, StringComparison.OrdinalIgnoreCase))
        {
            destino.Remove(claveVoz);
            return;
        }
        destino[claveVoz] = (nombre ?? "").Trim();
    }

    public static string? ConsultarNombreVozCloud(
        IReadOnlyDictionary<string, string>? voces,
        IReadOnlyDictionary<string, string>? nombres,
        TtsProvider proveedor,
        string? clave,
        string? voz)
    {
        var claveVoz = CrearClaveVozCloud(proveedor, clave);
        if (claveVoz is null || voces is null || nombres is null)
            return null;
        var vozId = (voz ?? "").Trim();
        if (vozId.Length == 0 ||
            !voces.TryGetValue(claveVoz, out var vozRegistrada) ||
            !string.Equals((vozRegistrada ?? "").Trim(), vozId, StringComparison.OrdinalIgnoreCase) ||
            !nombres.TryGetValue(claveVoz, out var nombre))
        {
            return null;
        }
        var nombreVoz = (nombre ?? "").Trim();
        return EsNombreVozCloudValido(nombreVoz, vozId) ? nombreVoz : null;
    }

    public string? ConsultarVozRecordada(TtsProvider proveedor, string? clave) =>
        ConsultarVozCloud(VocesCloudPorClave, proveedor, clave);

    public void RecordarVoz(TtsProvider proveedor, string? clave, string? voz) =>
        RegistrarVozCloud(VocesCloudPorClave, proveedor, clave, voz);

    public static string NormalizeAiSttPrompt(string? value)
    {
        var text = (value ?? "").Trim();
        return text.Length <= MaxAiSttPromptLength
            ? text
            : text[..MaxAiSttPromptLength].TrimEnd();
    }

    public void Save()
    {
        AiTrigger = AiTriggerValidator.Normalize(AiTrigger);
        AiPushToTalkKey = PushToTalkKey.Normalize(AiPushToTalkKey);
        if (string.IsNullOrWhiteSpace(AiSttBaseUrl))
            AiSttBaseUrl = DefaultAiSttBaseUrl;
        if (string.IsNullOrWhiteSpace(AiSttModel))
            AiSttModel = DefaultAiSttModel;
        if (string.IsNullOrWhiteSpace(AiSttLanguage))
            AiSttLanguage = DefaultAiSttLanguage;
        AiSttPrompt = NormalizeAiSttPrompt(AiSttPrompt);
        AiSttMaxAudioSecondsPerDay = Math.Clamp(
            AiSttMaxAudioSecondsPerDay, 0, MaxAiSttAudioSecondsPerDay);
        AiSttSilenceThresholdDb = double.IsNaN(AiSttSilenceThresholdDb)
            ? DefaultAiSttSilenceThresholdDb
            : Math.Clamp(AiSttSilenceThresholdDb,
                MinAiSttSilenceThresholdDb, MaxAiSttSilenceThresholdDb);
        AiSttMinVoiceMs = Math.Clamp(AiSttMinVoiceMs,
            MinAiSttMinVoiceMs, MaxAiSttMinVoiceMs);
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static bool CopiarDatosDeBardeadorSiFaltan()
    {
        var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var carpetaVieja = Path.Combine(applicationData, "Bardeador");
        return CopiarDatosDeBardeadorSiFaltan(carpetaVieja, ConfigDirectory);
    }

    internal static bool CopiarDatosDeBardeadorSiFaltan(string carpetaVieja, string carpetaNueva)
    {
        try
        {
            var marcador = Path.Combine(carpetaNueva, MigrationMarkerName);
            if (File.Exists(marcador))
                return true;

            Directory.CreateDirectory(carpetaNueva);
            if (!Directory.Exists(carpetaVieja))
            {
                CrearMarcadorMigracion(marcador);
                return true;
            }

            var todoOk = true;

            void CopiarCarpeta(string origen, string destino)
            {
                string[] archivos;
                string[] subcarpetas;
                try
                {
                    archivos = Directory.GetFiles(origen);
                    subcarpetas = Directory.GetDirectories(origen);
                }
                catch
                {
                    todoOk = false;
                    return;
                }

                foreach (var archivo in archivos)
                {
                    try
                    {
                        var nombre = Path.GetFileName(archivo);
                        if (EsArchivoExcluidoMigracion(nombre))
                            continue;
                        var destinoArchivo = Path.Combine(destino, nombre);
                        if (File.Exists(destinoArchivo))
                            continue;
                        var temp = destinoArchivo + ".migracion.tmp";
                        try
                        {
                            File.Copy(archivo, temp, overwrite: true);
                            File.Move(temp, destinoArchivo, overwrite: false);
                        }
                        catch
                        {
                            try
                            {
                                if (File.Exists(temp))
                                    File.Delete(temp);
                            }
                            catch
                            {
                            }
                            todoOk = false;
                        }
                    }
                    catch
                    {
                        todoOk = false;
                    }
                }

                foreach (var subcarpeta in subcarpetas)
                {
                    try
                    {
                        var nombre = Path.GetFileName(subcarpeta);
                        if (EsCarpetaExcluidaMigracion(nombre))
                            continue;
                        var destinoSub = Path.Combine(destino, nombre);
                        Directory.CreateDirectory(destinoSub);
                        CopiarCarpeta(subcarpeta, destinoSub);
                    }
                    catch
                    {
                        todoOk = false;
                    }
                }
            }

            CopiarCarpeta(carpetaVieja, carpetaNueva);
            if (!todoOk)
                return false;
            CrearMarcadorMigracion(marcador);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool EsArchivoExcluidoMigracion(string nombre) =>
        string.Equals(nombre, MigrationMarkerName, StringComparison.OrdinalIgnoreCase) ||
        nombre.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

    private static bool EsCarpetaExcluidaMigracion(string nombre) =>
        CarpetasExcluidasMigracion.Any(nombreCarpeta =>
            string.Equals(nombreCarpeta, nombre, StringComparison.OrdinalIgnoreCase));

    private static void CrearMarcadorMigracion(string marcador)
    {
        var temp = marcador + ".tmp";
        try
        {
            File.WriteAllText(temp, "");
            File.Move(temp, marcador, overwrite: false);
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
            catch
            {
            }
            throw;
        }
    }

    private static void MigrateLegacyData()
    {
        var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var legacyDirectory = Path.Combine(applicationData, "NowPlayingTTS");
        if (!Directory.Exists(legacyDirectory))
            return;

        Directory.CreateDirectory(ConfigDirectory);

        foreach (var fileName in new[] { "config.json", "aws.protected" })
        {
            var oldPath = Path.Combine(legacyDirectory, fileName);
            var newPath = Path.Combine(ConfigDirectory, fileName);
            if (File.Exists(oldPath) && !File.Exists(newPath))
                File.Copy(oldPath, newPath);
        }
    }
}

public sealed class MigracionDatosIncompletaException : Exception
{
    public MigracionDatosIncompletaException()
        : base(AppConfig.MigrationFailedMessage)
    {
    }
}
