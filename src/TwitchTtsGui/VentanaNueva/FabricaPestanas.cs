using TwitchTtsApp;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Logging;
using TwitchTtsApp.Voice;

namespace TwitchTtsGui.VentanaNueva;

internal readonly record struct DefinicionPestana(string Titulo, UserControl Contenido);

internal static class FabricaPestanas
{
    public static IReadOnlyList<DefinicionPestana> CrearTodas(
        AppConfig config,
        AppConfig.AwsSecret secret,
        AiHistory history,
        AiMemory memory,
        PushToTalkCoordinator pushToTalk,
        AppLogger? logger = null,
        Action? alGuardarIa = null,
        Func<string, bool>? enviarAviso = null,
        Func<IReadOnlyList<string>>? listarVocesWindows = null,
        IVozOpcionesLoader? cargadorOpciones = null,
        TtsQueue? queue = null,
        TtsUsageTracker? usageTracker = null,
        IVoiceToAiMonitor? voiceToAi = null,
        Action? guardarConfig = null,
        Action<AppConfig.AwsSecret>? guardarSecret = null,
        ControladorTwitch? controladorTwitch = null,
        Func<IWin32Window?, TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>>? confirmarLoginTwitch = null,
        CancellationToken tokenVidaApp = default,
        Action? limpiarCooldownsIa = null,
        AvisoVozEstado? avisoVoz = null)
    {
        return
        [
            new("Inicio", new PestanaInicio(
                usageTracker,
                controladorTwitch,
                confirmarLoginTwitch,
                logger: logger,
                config: config,
                guardarConfig: guardarConfig,
                tokenVidaApp: tokenVidaApp,
                cola: queue,
                limpiarCooldownsIa: limpiarCooldownsIa,
                avisoVoz: avisoVoz)),
            new("Personalidad", new PestanaPersonalidad(config, logger, guardarConfig)),
            new("IA", new PestanaIA(
                config, secret, logger,
                guardarConfig: guardarConfig,
                guardarSecret: guardarSecret,
                alGuardar: alGuardarIa,
                enviarAviso: enviarAviso)),
            new("Voz", new PestanaVoz(
                config,
                secret,
                pushToTalk,
                logger,
                guardarConfig: guardarConfig,
                guardarSecret: guardarSecret,
                listarVocesWindows: listarVocesWindows,
                cargadorOpciones: cargadorOpciones,
                queue: queue,
                usageTracker: usageTracker,
                voiceToAi: voiceToAi,
                avisoVoz: avisoVoz)),
            new("Filtros", new PestanaFiltros(config, logger, guardarConfig)),
            new("Memoria", new PestanaMemoria(config, history, memory, logger, guardarConfig)),
            new("Logs", new PestanaLogs())
        ];
    }
}
