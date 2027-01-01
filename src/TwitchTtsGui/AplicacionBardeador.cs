using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using TwitchTtsApp;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Logging;
using TwitchTtsApp.Voice;

namespace TwitchTtsGui;

internal sealed class AplicacionBardeadorOpciones
{
    public AppConfig? Config { get; init; }
    public AppConfig.AwsSecret? Secret { get; init; }
    public AppLogger? Logger { get; init; }
    public Action? GuardarConfig { get; init; }
    public Action<AppConfig.AwsSecret>? GuardarSecret { get; init; }
    public string? AiHistoryPath { get; init; }
    public string? AiMemoryPath { get; init; }
    public string? AiUserLimiterPath { get; init; }
    public string? SttUsagePath { get; init; }
    public string? TtsUsagePath { get; init; }
    public Func<PushToTalkCoordinator>? CrearPushToTalk { get; init; }
    public Func<AppConfig, string, ITranscriber>? CrearTranscriber { get; init; }
    public Action? LimpiarTemporalesPtt { get; init; }
    public Func<CancellationToken, Task>? IniciarLocal { get; init; }
    public Func<Task>? DetenerLocal { get; init; }
    public Func<CancellationToken, Task>? ReconectarTwitch { get; init; }
    public Func<Task>? DetenerTwitch { get; init; }
    public Func<CancellationToken, Task>? IniciarKick { get; init; }
    public Func<Task>? DetenerKick { get; init; }
    public TimeSpan? PresupuestoCierre { get; init; }
}

internal sealed record ResultadoInicio(
    bool Iniciado,
    bool PuertoOcupado,
    bool Cancelado,
    bool Error);

internal sealed class AvisoVozEstado
{
    private readonly object sync = new();
    private string? texto;

    public event Action? Cambio;

    public string? Texto
    {
        get
        {
            lock (sync)
                return texto;
        }
    }

    public void Actualizar(string? nuevoTexto)
    {
        var cambio = false;
        lock (sync)
        {
            if (!string.Equals(texto, nuevoTexto, StringComparison.Ordinal))
            {
                texto = nuevoTexto;
                cambio = true;
            }
        }

        if (!cambio)
            return;

        var handlers = Cambio;
        if (handlers is null)
            return;

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception)
            {
            }
        }
    }

    public static string? TextoPara(VozGuardadaEstado estado) => estado switch
    {
        VozGuardadaEstado.SinVoz =>
            "No hay una voz guardada para el proveedor de voz actual. Elegí una voz en la pestaña Voz.",
        VozGuardadaEstado.NoDisponible =>
            "La voz guardada no está disponible para la clave actual del proveedor de voz. Cargá las voces y elegí una voz.",
        _ => null
    };
}

internal sealed class AplicacionBardeador
{
    private enum EstadoVida
    {
        NoIniciado,
        Iniciando,
        Iniciado,
        Cerrando,
        Cerrado,
        ApagadoWindows
    }

    private const string ConsumoGuardarFalloEvent = "CONSUMO_GUARDAR_FALLO";
    private const string ConsumoGuardarFalloTexto = "Consumo: no se pudo guardar el registro.";
    private const string CierreTimeoutEvent = "CIERRE_TIMEOUT";

    private readonly AppConfig config;
    private readonly AppConfig.AwsSecret secret;
    private readonly AppLogger? logger;
    private readonly CancellationTokenSource cancellation = new();
    private readonly PushToTalkCoordinator pushToTalk;
    private readonly AiHistory aiHistory;
    private readonly AiMemory aiMemory;
    private readonly AiUserLimiter aiUserLimiter;
    private readonly SttRateLimiter sttRateLimiter;
    private readonly SttService sttService;
    private readonly AiServiceHolder aiServiceHolder;
    private readonly TtsUsageTracker usageTracker;
    private readonly TtsEngine engine;
    private readonly TwitchOAuthService oauth;
    private readonly TtsQueue queue;
    private readonly ChatMessageHandler chatMessageHandler;
    private readonly VoiceToAiProcessor voiceProcessor;
    private readonly TwitchChatSource twitch;
    private readonly ControladorTwitch controladorTwitch;
    private readonly KickRelayClient kick;
    private readonly LocalServer server;
    private readonly Action guardarConfig;
    private readonly Action<AppConfig.AwsSecret> guardarSecret;
    private readonly Action limpiarTemporalesPtt;
    private readonly Func<CancellationToken, Task> iniciarLocal;
    private readonly Func<Task> detenerLocal;
    private readonly Func<CancellationToken, Task> reconectarTwitch;
    private readonly Func<Task> detenerTwitch;
    private readonly Func<CancellationToken, Task> iniciarKick;
    private readonly Func<Task> detenerKick;
    private readonly TimeSpan presupuestoCierre;
    private readonly object guardadoLock = new();
    private readonly object estadoLock = new();
    private readonly AvisoVozEstado avisoVoz = new();
    private readonly object avisoVozLock = new();
    private (TtsProvider Proveedor, string Voz, string HuellaClave)? snapshotAvisoVoz;

    private EstadoVida estado = EstadoVida.NoIniciado;
    private Task<ResultadoInicio>? tareaInicio;
    private Task? tareaCierre;
    private bool pttAplicado;
    private bool eventosDesuscritos;
    private int inicioAbandonado;
    private int timeoutCierreRegistrado;

    public event Action<string>? MensajeEstado;
    public event Action<string>? EstadoPtt;
    public event Action<string>? MensajeTeclaPtt;
    public event Action<string>? TeclaPttCapturada;
    public event Action<string, bool>? EstadoVozATexto;
    public event Action<string>? UltimoTextoVozATexto;
    public event Action<TtsProvider, TtsProvider>? RespaldoTtsUsado;
    public event Action<string>? ErrorReproduccionAudio;
    public event Action<EstadoTwitch>? EstadoTwitchCambiado;
    public event Action<string>? EstadoKickCambiado;
    public event Action<string>? MensajeChatTwitch;

    public AplicacionBardeador(AppLogger? logger = null)
        : this(new AplicacionBardeadorOpciones { Logger = logger })
    {
    }

    internal AplicacionBardeador(AplicacionBardeadorOpciones opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);

        logger = opciones.Logger;
        config = opciones.Config ?? AppConfig.Load();
        guardarConfig = opciones.GuardarConfig ?? config.Save;

        pushToTalk = opciones.CrearPushToTalk?.Invoke()
            ?? new PushToTalkCoordinator(logger: logger);
        aiHistory = opciones.AiHistoryPath is { Length: > 0 } historyPath
            ? new AiHistory(historyPath, logger)
            : new AiHistory(logger);
        aiMemory = opciones.AiMemoryPath is { Length: > 0 } memoryPath
            ? new AiMemory(memoryPath, logger: logger)
            : new AiMemory(logger);
        aiUserLimiter = opciones.AiUserLimiterPath is { Length: > 0 } userLimiterPath
            ? new AiUserLimiter(userLimiterPath, logger: logger)
            : new AiUserLimiter(logger);
        sttRateLimiter = new SttRateLimiter(
            SttRateLimiter.DefaultMaxPerMinute,
            SttRateLimiter.DefaultMaxPerDay,
            opciones.SttUsagePath ?? AppConfig.SttUsagePath,
            logger: logger);

        secret = opciones.Secret ?? SecretProtector.Load();
        guardarSecret = opciones.GuardarSecret ?? SecretProtector.Save;

        sttService = new SttService(sttRateLimiter, logger);
        aiServiceHolder = new AiServiceHolder();
        aiServiceHolder.Rebuild(config, logger);
        usageTracker = opciones.TtsUsagePath is { Length: > 0 } usagePath
            ? new TtsUsageTracker(usagePath)
            : new TtsUsageTracker();
        engine = new TtsEngine(config, secret, usageTracker, logger);
        oauth = new TwitchOAuthService(config, secret);
        queue = new TtsQueue(config, engine, logger);
        chatMessageHandler = new ChatMessageHandler(
            config, queue, aiServiceHolder, aiHistory, aiUserLimiter,
            text => twitch!.TrySendMessage(text),
            secret.TwitchUsername,
            aiMemory: aiMemory);
        var transcriberFactory = opciones.CrearTranscriber
            ?? ((currentConfig, apiKey) => new GroqTranscriber(
                currentConfig.AiSttBaseUrl,
                apiKey,
                currentConfig.AiSttModel,
                currentConfig.AiSttLanguage,
                currentConfig.AiSttPrompt,
                logger: logger));
        voiceProcessor = new VoiceToAiProcessor(
            config,
            sttService,
            transcriberFactory,
            () => secret.AiSttApiKey ?? "",
            () => string.IsNullOrWhiteSpace(config.TwitchChannel)
                ? secret.TwitchUsername
                : config.TwitchChannel,
            chatMessageHandler);
        twitch = new TwitchChatSource(config, secret, oauth, HandleMessage);
        controladorTwitch = new ControladorTwitch(
            config,
            secret,
            twitch,
            CanjesTwitchSinOperacion.Instancia,
            oauth,
            GuardarConfig,
            GuardarSecret);
        kick = new KickRelayClient(secret, HandleMessage);
        server = new LocalServer(config, queue, GuardarConfig, GuardarSecret);

        limpiarTemporalesPtt = opciones.LimpiarTemporalesPtt
            ?? PushToTalkRecorder.CleanupTempFiles;
        iniciarLocal = opciones.IniciarLocal ?? (token => server.StartAsync(token));
        detenerLocal = opciones.DetenerLocal ?? (() => server.StopAsync());
        reconectarTwitch = opciones.ReconectarTwitch
            ?? (token => controladorTwitch.ReconectarAsync(token));
        detenerTwitch = opciones.DetenerTwitch
            ?? (() => controladorTwitch.DetenerAsync());
        iniciarKick = opciones.IniciarKick ?? (token => kick.StartAsync(token));
        detenerKick = opciones.DetenerKick ?? (() => kick.StopAsync());
        presupuestoCierre = opciones.PresupuestoCierre ?? TimeSpan.FromSeconds(10);

        pushToTalk.StatusChanged += OnPttStatusChanged;
        pushToTalk.KeyMessageChanged += OnPttKeyMessageChanged;
        pushToTalk.KeyCaptured += OnPttKeyCaptured;
        pushToTalk.RecordingFinished += OnPttRecordingFinished;
        pushToTalk.RecordingFailed += OnPttRecordingFailed;
        pushToTalk.ErrorMessage += OnPttErrorMessage;
        usageTracker.PersistenceFailed += OnUsagePersistenceFailed;
        voiceProcessor.StatusChanged += OnVoiceStatusChanged;
        voiceProcessor.LastTextChanged += OnVoiceLastTextChanged;
        engine.FallbackUsed += OnEngineFallbackUsed;
        engine.VozGuardadaCambio += OnEngineVozGuardadaCambio;
        queue.PlaybackError += OnQueuePlaybackError;
        controladorTwitch.EstadoCambiado += OnTwitchStateChanged;
        kick.StatusChanged += OnKickStatusChanged;
        twitch.StatusChanged += OnTwitchStatusChanged;
    }

    public AppConfig Config => config;
    public AppConfig.AwsSecret Secret => secret;
    public AppLogger? Logger => logger;
    public CancellationToken Token => cancellation.Token;
    public bool EsApagadoWindowsRapido
    {
        get
        {
            lock (estadoLock)
                return estado == EstadoVida.ApagadoWindows;
        }
    }
    public PushToTalkCoordinator PushToTalk => pushToTalk;
    public AiHistory History => aiHistory;
    public AiMemory Memory => aiMemory;
    public AiUserLimiter UserLimiter => aiUserLimiter;
    public SttRateLimiter SttRateLimiter => sttRateLimiter;
    public SttService SttService => sttService;
    public AiServiceHolder AiServiceHolder => aiServiceHolder;
    public TtsUsageTracker UsageTracker => usageTracker;
    public TtsEngine Engine => engine;
    public AvisoVozEstado AvisoVoz => avisoVoz;
    public TwitchOAuthService OAuth => oauth;
    public TtsQueue Queue => queue;
    public ChatMessageHandler ChatHandler => chatMessageHandler;
    public VoiceToAiProcessor VoiceToAi => voiceProcessor;
    public ControladorTwitch ControladorTwitch => controladorTwitch;
    public KickRelayClient Kick => kick;
    public LocalServer Server => server;

    public Task<ResultadoInicio> IniciarAsync()
    {
        TaskCompletionSource<ResultadoInicio> tcs;
        lock (estadoLock)
        {
            if (estado is EstadoVida.Cerrando or EstadoVida.Cerrado or EstadoVida.ApagadoWindows
                || cancellation.IsCancellationRequested)
            {
                return Task.FromResult(new ResultadoInicio(
                    false, false, true, false));
            }

            if (tareaInicio is not null)
                return tareaInicio;

            estado = EstadoVida.Iniciando;
            tcs = new TaskCompletionSource<ResultadoInicio>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            tareaInicio = tcs.Task;
        }

        _ = IniciarCoreAsync(tcs);
        return tcs.Task;
    }

    public Task CerrarAsync()
    {
        TaskCompletionSource tcs;
        lock (estadoLock)
        {
            if (estado == EstadoVida.ApagadoWindows)
                return Task.CompletedTask;
            if (tareaCierre is not null)
                return tareaCierre;
            if (estado == EstadoVida.Cerrado)
            {
                tareaCierre = Task.CompletedTask;
                return tareaCierre;
            }

            estado = EstadoVida.Cerrando;
            tcs = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            tareaCierre = tcs.Task;
        }

        var reloj = Stopwatch.StartNew();

        // El cierre corre aca primero: cancelar el token, desuscribir eventos,
        // hacer el flush temprano y disponer PTT en el hilo llamador (UI) antes
        // de pasar el resto al threadpool.
        try
        {
            cancellation.Cancel();
        }
        catch (Exception ex)
        {
            RegistrarError("CIERRE_CANCELAR_FALLO", ex);
        }

        DesuscribirEventosServicios();
        FlushUserLimiterSeguro("CIERRE_USUARIOS_FALLO");
        FlushMemorySeguro("CIERRE_MEMORIA_FALLO");

        // PTT se libera en el hilo que lo instalo (UI) para que el hook global
        // se quite desde el mismo hilo antes del Task.Run.
        try
        {
            pushToTalk.Dispose();
        }
        catch (Exception ex)
        {
            RegistrarError("PTT_DISPOSE_FALLO", ex);
        }

        try
        {
            var interna = Task.Run(() => CerrarCoreAsync(reloj, presupuestoCierre));
            _ = CompletarCierrePublicoAsync(interna, reloj, presupuestoCierre, tcs);
        }
        catch (Exception ex)
        {
            RegistrarError("CIERRE_FALLO", ex);
            lock (estadoLock)
            {
                if (estado == EstadoVida.Cerrando)
                    estado = EstadoVida.Cerrado;
            }
            tcs.TrySetResult();
        }

        return tareaCierre;
    }

    public void CierreRapidoPorApagado()
    {
        lock (estadoLock)
        {
            if (estado == EstadoVida.ApagadoWindows)
                return;
            estado = EstadoVida.ApagadoWindows;
        }

        DesuscribirEventosServicios();
        FlushUserLimiterSeguro("CIERRE_RAPIDO_USUARIOS_FALLO");
        FlushMemorySeguro("CIERRE_RAPIDO_MEMORIA_FALLO");
        try
        {
            cancellation.Cancel();
        }
        catch (Exception ex)
        {
            RegistrarError("CIERRE_RAPIDO_CANCELAR_FALLO", ex);
        }
    }

    public void GuardarConfig()
    {
        lock (guardadoLock)
            guardarConfig();
        ActualizarAvisoVozTrasGuardar();
    }

    public void GuardarSecret(AppConfig.AwsSecret valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        lock (guardadoLock)
            guardarSecret(valor);
        ActualizarAvisoVozTrasGuardar();
    }

    public bool TryEnviarMensajeChat(string texto) => twitch.TrySendMessage(texto);

    public string UltimoErrorEnvioChat => twitch.LastSendError;

    public void RecargarIa() => aiServiceHolder.Rebuild(config, logger);

    public void AplicarConfiguracionPtt(bool? habilitado = null)
    {
        if (EstaCerrandoOCerrado())
            return;

        try
        {
            pushToTalk.ApplyConfiguration(new PushToTalkConfiguration(
                habilitado ?? config.AiPushToTalkEnabled,
                config.AiPushToTalkKey,
                config.AiPushToTalkDevice));
        }
        catch (Exception ex)
        {
            RegistrarError("PTT_APLICAR_FALLO", ex);
        }
    }

    public void LimpiarCooldownsIa() => chatMessageHandler.ClearAiCooldowns();

    private async Task IniciarCoreAsync(TaskCompletionSource<ResultadoInicio> tcs)
    {
        var puertoOcupado = false;
        var error = false;
        var cancelado = false;
        var localIniciado = false;
        var twitchCompletado = false;
        var kickCompletado = false;

        try
        {
            bool aplicarPtt;
            lock (estadoLock)
            {
                aplicarPtt = estado == EstadoVida.Iniciando && !pttAplicado;
                if (aplicarPtt)
                    pttAplicado = true;
            }

            if (aplicarPtt)
            {
                try
                {
                    pushToTalk.ApplyConfiguration(new PushToTalkConfiguration(
                        config.AiPushToTalkEnabled,
                        config.AiPushToTalkKey,
                        config.AiPushToTalkDevice));
                }
                catch (Exception ex)
                {
                    RegistrarError("PTT_APLICAR_FALLO", ex);
                }
            }

            if (EstaCanceladoOCerrado())
                cancelado = true;

            if (!cancelado)
            {
                try
                {
                    await iniciarLocal(Token).ConfigureAwait(false);
                    localIniciado = true;
                }
                catch (Exception ex) when (EsPuertoOcupado(ex))
                {
                    puertoOcupado = true;
                    RegistrarCodigo("LOCAL_PUERTO_OCUPADO", "AddressAlreadyInUse");
                    EmitirEvento(() => MensajeEstado?.Invoke(
                        $"Servidor local: puerto {config.Port} ocupado"));
                }
                catch (OperationCanceledException) when (EstaCanceladoOCerrado())
                {
                    cancelado = true;
                }
                catch (Exception ex)
                {
                    error = true;
                    RegistrarError("LOCAL_INICIO_FALLO", ex);
                    EmitirEvento(() => MensajeEstado?.Invoke(
                        "Servidor local: no se pudo iniciar."));
                }

                if (!cancelado && EstaCanceladoOCerrado())
                    cancelado = true;
            }

            if (!cancelado)
            {
                try
                {
                    await reconectarTwitch(Token).ConfigureAwait(false);
                    twitchCompletado = true;
                }
                catch (OperationCanceledException) when (EstaCanceladoOCerrado())
                {
                    cancelado = true;
                }
                catch (Exception ex)
                {
                    if (EstaCanceladoOCerrado())
                    {
                        cancelado = true;
                    }
                    else
                    {
                        error = true;
                        RegistrarError("TWITCH_INICIO_FALLO", ex);
                    }
                }

                if (!cancelado && EstaCanceladoOCerrado())
                    cancelado = true;
            }

            if (!cancelado)
            {
                try
                {
                    await iniciarKick(Token).ConfigureAwait(false);
                    kickCompletado = true;
                }
                catch (OperationCanceledException) when (EstaCanceladoOCerrado())
                {
                    cancelado = true;
                }
                catch (Exception ex)
                {
                    if (EstaCanceladoOCerrado())
                    {
                        cancelado = true;
                    }
                    else
                    {
                        error = true;
                        RegistrarError("KICK_INICIO_FALLO", ex);
                    }
                }

                if (!cancelado && EstaCanceladoOCerrado())
                    cancelado = true;
            }
        }
        catch (Exception ex)
        {
            error = true;
            RegistrarError("INICIO_FALLO", ex);
        }
        finally
        {
            bool cierreGano;
            lock (estadoLock)
            {
                cierreGano = estado is EstadoVida.Cerrando
                    or EstadoVida.Cerrado
                    or EstadoVida.ApagadoWindows
                    || Token.IsCancellationRequested;
                if (estado == EstadoVida.Iniciando && !cierreGano)
                    estado = EstadoVida.Iniciado;
            }

            cancelado = cancelado || cierreGano;
            var resultado = new ResultadoInicio(
                !cancelado, puertoOcupado, cancelado, error);

            if (cancelado && Volatile.Read(ref inicioAbandonado) != 0)
            {
                if (localIniciado)
                    InvocarDetencionTardia(detenerLocal, "LOCAL_DETENER_TARDIO_FALLO");
                if (twitchCompletado)
                    InvocarDetencionTardia(detenerTwitch, "TWITCH_DETENER_TARDIO_FALLO");
                if (kickCompletado)
                    InvocarDetencionTardia(detenerKick, "KICK_DETENER_TARDIO_FALLO");
            }

            tcs.TrySetResult(resultado);
        }
    }

    private async Task CerrarCoreAsync(Stopwatch reloj, TimeSpan presupuesto)
    {
        var margenMs = Math.Min(200d, Math.Max(20d, presupuesto.TotalMilliseconds * 0.1));
        var limiteEspera = presupuesto - TimeSpan.FromMilliseconds(margenMs);
        if (limiteEspera < TimeSpan.Zero)
            limiteEspera = TimeSpan.Zero;

        try
        {
            try
            {
                limpiarTemporalesPtt();
            }
            catch (Exception ex)
            {
                RegistrarError("PTT_TEMPORALES_FALLO", ex);
            }

            Task<ResultadoInicio>? inicio;
            lock (estadoLock)
                inicio = tareaInicio;

            if (inicio is not null)
            {
                var restante = Restante(reloj, limiteEspera);
                var terminada = restante > TimeSpan.Zero
                    && await EsperarConLimiteAsync(inicio, restante).ConfigureAwait(false);
                if (!terminada)
                {
                    MarcarTimeoutCierre();
                    Volatile.Write(ref inicioAbandonado, 1);
                    ObservarTarea(inicio, "INICIO_TARDIO_FALLO");
                }
                else
                {
                    try
                    {
                        await inicio.ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        RegistrarError("INICIO_TARDIO_FALLO", ex);
                    }
                }
            }

            await EjecutarDetencionAsync(
                detenerTwitch, "TWITCH_DETENER_FALLO", reloj, limiteEspera)
                .ConfigureAwait(false);
            await EjecutarDetencionAsync(
                detenerKick, "KICK_DETENER_FALLO", reloj, limiteEspera)
                .ConfigureAwait(false);
            await EjecutarDetencionAsync(
                detenerLocal, "LOCAL_DETENER_FALLO", reloj, limiteEspera)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RegistrarError("CIERRE_FALLO", ex);
        }
        finally
        {
            // Se repite siempre despues de detener los servicios, incluso si
            // vencio el presupuesto.
            FlushUserLimiterSeguro("CIERRE_USUARIOS_FALLO");
            FlushMemorySeguro("CIERRE_MEMORIA_FALLO");

            try
            {
                var restante = presupuesto - reloj.Elapsed;
                if (restante > TimeSpan.FromSeconds(2))
                    restante = TimeSpan.FromSeconds(2);
                if (restante < TimeSpan.Zero)
                    restante = TimeSpan.Zero;
                logger?.Flush(restante);
            }
            catch (Exception ex)
            {
                RegistrarError("CIERRE_LOG_FALLO", ex);
            }

            lock (estadoLock)
            {
                if (estado == EstadoVida.Cerrando)
                    estado = EstadoVida.Cerrado;
            }
        }
    }

    private async Task CompletarCierrePublicoAsync(
        Task interna,
        Stopwatch reloj,
        TimeSpan presupuesto,
        TaskCompletionSource tcs)
    {
        try
        {
            var restante = presupuesto - reloj.Elapsed;
            var terminada = interna.IsCompleted
                || (restante > TimeSpan.Zero
                    && await EsperarConLimiteAsync(interna, restante).ConfigureAwait(false));
            if (!terminada)
            {
                MarcarTimeoutCierre();
                ObservarTarea(interna, "CIERRE_TAREA_FALLO");
                lock (estadoLock)
                {
                    if (estado == EstadoVida.Cerrando)
                        estado = EstadoVida.Cerrado;
                }
            }
            else
            {
                try
                {
                    await interna.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    RegistrarError("CIERRE_FALLO", ex);
                }
            }
        }
        catch (Exception ex)
        {
            RegistrarError("CIERRE_FALLO", ex);
        }
        finally
        {
            tcs.TrySetResult();
        }
    }

    private async Task EjecutarDetencionAsync(
        Func<Task> detener,
        string eventoFallo,
        Stopwatch reloj,
        TimeSpan limiteEspera)
    {
        var restante = Restante(reloj, limiteEspera);
        if (restante <= TimeSpan.Zero)
        {
            MarcarTimeoutCierre();
            return;
        }

        Task tarea;
        try
        {
            tarea = detener() ?? Task.CompletedTask;
        }
        catch (Exception ex)
        {
            RegistrarError(eventoFallo, ex);
            return;
        }

        if (!tarea.IsCompleted)
        {
            var terminada = await EsperarConLimiteAsync(tarea, restante).ConfigureAwait(false);
            if (!terminada)
            {
                MarcarTimeoutCierre();
                ObservarTarea(tarea, eventoFallo);
                return;
            }
        }

        try
        {
            await tarea.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RegistrarError(eventoFallo, ex);
        }
    }

    private static async Task<bool> EsperarConLimiteAsync(Task tarea, TimeSpan restante)
    {
        if (tarea.IsCompleted)
            return true;
        if (restante <= TimeSpan.Zero)
            return false;

        using var cts = new CancellationTokenSource();
        var delay = Task.Delay(restante, cts.Token);
        var ganadora = await Task.WhenAny(tarea, delay).ConfigureAwait(false);
        if (ReferenceEquals(ganadora, tarea))
        {
            cts.Cancel();
            return true;
        }
        return false;
    }

    private static TimeSpan Restante(Stopwatch reloj, TimeSpan limite)
    {
        var restante = limite - reloj.Elapsed;
        return restante > TimeSpan.Zero ? restante : TimeSpan.Zero;
    }

    private void MarcarTimeoutCierre()
    {
        if (Interlocked.Exchange(ref timeoutCierreRegistrado, 1) == 0)
            logger?.Log(CierreTimeoutEvent);
    }

    private void ObservarTarea(Task tarea, string evento)
    {
        _ = tarea.ContinueWith(
            t =>
            {
                try
                {
                    if (t.IsFaulted && t.Exception is not null)
                        RegistrarError(evento, t.Exception.GetBaseException());
                }
                catch
                {
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void InvocarDetencionTardia(Func<Task> detener, string eventoFallo)
    {
        try
        {
            var tarea = detener();
            if (tarea is not null && !tarea.IsCompleted)
                ObservarTarea(tarea, eventoFallo);
        }
        catch (Exception ex)
        {
            RegistrarError(eventoFallo, ex);
        }
    }

    private void FlushUserLimiterSeguro(string eventoFallo)
    {
        try
        {
            aiUserLimiter.Flush();
        }
        catch (Exception ex)
        {
            RegistrarError(eventoFallo, ex);
        }
    }

    private void FlushMemorySeguro(string eventoFallo)
    {
        try
        {
            aiMemory.Flush();
        }
        catch (Exception ex)
        {
            RegistrarError(eventoFallo, ex);
        }
    }

    private static bool EsPuertoOcupado(Exception ex)
    {
        for (var actual = ex; actual is not null; actual = actual.InnerException)
        {
            if (actual is SocketException
                {
                    SocketErrorCode: SocketError.AddressAlreadyInUse
                })
            {
                return true;
            }
        }
        return false;
    }

    private bool EstaCanceladoOCerrado()
    {
        lock (estadoLock)
        {
            return estado is EstadoVida.Cerrando or EstadoVida.Cerrado or EstadoVida.ApagadoWindows
                || cancellation.IsCancellationRequested;
        }
    }

    private bool EstaCerrandoOCerrado()
    {
        lock (estadoLock)
        {
            return estado is EstadoVida.Cerrando or EstadoVida.Cerrado or EstadoVida.ApagadoWindows;
        }
    }

    private bool PuedeEmitirEventos()
    {
        lock (estadoLock)
        {
            return estado is not (EstadoVida.Cerrando or EstadoVida.Cerrado or EstadoVida.ApagadoWindows);
        }
    }

    private void EmitirEvento(Action emitir)
    {
        if (!PuedeEmitirEventos())
            return;
        try
        {
            emitir();
        }
        catch (Exception ex)
        {
            RegistrarError("EVENTO_FALLO", ex);
        }
    }

    private void RegistrarError(string evento, Exception ex)
    {
        logger?.LogException(evento, ex);
    }

    private void RegistrarCodigo(string evento, string? codigo = null)
    {
        logger?.Log(evento, codigo);
    }

    private void DesuscribirEventosServicios()
    {
        lock (estadoLock)
        {
            if (eventosDesuscritos)
                return;
            eventosDesuscritos = true;
        }

        pushToTalk.StatusChanged -= OnPttStatusChanged;
        pushToTalk.KeyMessageChanged -= OnPttKeyMessageChanged;
        pushToTalk.KeyCaptured -= OnPttKeyCaptured;
        pushToTalk.RecordingFinished -= OnPttRecordingFinished;
        pushToTalk.RecordingFailed -= OnPttRecordingFailed;
        pushToTalk.ErrorMessage -= OnPttErrorMessage;
        usageTracker.PersistenceFailed -= OnUsagePersistenceFailed;
        voiceProcessor.StatusChanged -= OnVoiceStatusChanged;
        voiceProcessor.LastTextChanged -= OnVoiceLastTextChanged;
        engine.FallbackUsed -= OnEngineFallbackUsed;
        engine.VozGuardadaCambio -= OnEngineVozGuardadaCambio;
        queue.PlaybackError -= OnQueuePlaybackError;
        controladorTwitch.EstadoCambiado -= OnTwitchStateChanged;
        kick.StatusChanged -= OnKickStatusChanged;
        twitch.StatusChanged -= OnTwitchStatusChanged;
    }

    private void OnPttStatusChanged(string text)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => EstadoPtt?.Invoke(text));
    }

    private void OnPttKeyMessageChanged(string text)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => MensajeTeclaPtt?.Invoke(text));
    }

    private void OnPttKeyCaptured(string key)
    {
        if (EstaCerrandoOCerrado())
            return;
        config.AiPushToTalkKey = key;
        EmitirEvento(() => TeclaPttCapturada?.Invoke(key));
    }

    private void OnPttRecordingFinished(string path, double durationSeconds)
    {
        if (EstaCerrandoOCerrado())
            return;
        _ = ProcesarAudioPttSeguroAsync(path, durationSeconds);
    }

    private void OnPttRecordingFailed(string text)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => MensajeEstado?.Invoke(text));
    }

    private void OnPttErrorMessage(string text)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => MensajeEstado?.Invoke(text));
    }

    private void OnUsagePersistenceFailed(Exception ex)
    {
        if (EstaCerrandoOCerrado())
            return;
        RegistrarError(ConsumoGuardarFalloEvent, ex);
        EmitirEvento(() => MensajeEstado?.Invoke(ConsumoGuardarFalloTexto));
    }

    private void OnVoiceStatusChanged(string text, bool warning)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => EstadoVozATexto?.Invoke(text, warning));
    }

    private void OnVoiceLastTextChanged(string text)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => UltimoTextoVozATexto?.Invoke(text));
    }

    private void OnEngineFallbackUsed(TtsProvider primary, TtsProvider fallback)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => RespaldoTtsUsado?.Invoke(primary, fallback));
    }

    private void OnEngineVozGuardadaCambio(TtsProvider provider, VozGuardadaEstado estado)
    {
        if (EstaCerrandoOCerrado())
            return;
        if (provider != config.Provider)
            return;
        if (provider is not (TtsProvider.FishAudio or TtsProvider.ElevenLabs or TtsProvider.TtsMonster))
            return;

        if (estado == VozGuardadaEstado.Ok)
        {
            LimpiarAvisoVoz();
            return;
        }

        var texto = AvisoVozEstado.TextoPara(estado);
        if (texto is null)
            return;

        var snapshot = (
            provider,
            ObtenerVozGuardada(provider),
            engine.ObtenerHuellaClaveActual(provider));
        lock (avisoVozLock)
        {
            snapshotAvisoVoz = snapshot;
            avisoVoz.Actualizar(texto);
        }
    }

    private void ActualizarAvisoVozTrasGuardar()
    {
        var provider = config.Provider;
        if (provider is not (TtsProvider.FishAudio or TtsProvider.ElevenLabs or TtsProvider.TtsMonster))
        {
            LimpiarAvisoVoz();
            return;
        }

        var estado = engine.EvaluarVozGuardadaEnCache(provider);
        if (estado != VozGuardadaEstado.Desconocido)
        {
            var texto = AvisoVozEstado.TextoPara(estado);
            if (texto is null)
            {
                LimpiarAvisoVoz();
            }
            else
            {
                var snapshot = (
                    provider,
                    ObtenerVozGuardada(provider),
                    engine.ObtenerHuellaClaveActual(provider));
                lock (avisoVozLock)
                {
                    snapshotAvisoVoz = snapshot;
                    avisoVoz.Actualizar(texto);
                }
            }
            return;
        }

        var actual = (
            provider,
            ObtenerVozGuardada(provider),
            engine.ObtenerHuellaClaveActual(provider));
        lock (avisoVozLock)
        {
            if (snapshotAvisoVoz is { } snapshot && !snapshot.Equals(actual))
            {
                snapshotAvisoVoz = null;
                avisoVoz.Actualizar(null);
            }
        }
    }

    private void LimpiarAvisoVoz()
    {
        lock (avisoVozLock)
        {
            snapshotAvisoVoz = null;
            avisoVoz.Actualizar(null);
        }
    }

    private string ObtenerVozGuardada(TtsProvider provider) => provider switch
    {
        TtsProvider.FishAudio => config.FishAudioVoiceId ?? "",
        TtsProvider.ElevenLabs => config.ElevenLabsVoiceId ?? "",
        TtsProvider.TtsMonster => config.TtsMonsterVoiceId ?? "",
        _ => ""
    };

    private void OnQueuePlaybackError(Exception ex)
    {
        if (EstaCerrandoOCerrado())
            return;
        var tipo = ex.GetType().Name;
        EmitirEvento(() => ErrorReproduccionAudio?.Invoke(tipo));
    }

    private void OnTwitchStateChanged(EstadoTwitch estado)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => EstadoTwitchCambiado?.Invoke(estado));
    }

    private void OnKickStatusChanged(string message)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => EstadoKickCambiado?.Invoke(message));
    }

    private void OnTwitchStatusChanged(string message)
    {
        if (EstaCerrandoOCerrado())
            return;
        EmitirEvento(() => MensajeChatTwitch?.Invoke(message));
    }

    private async Task ProcesarAudioPttSeguroAsync(string wavPath, double durationSeconds)
    {
        try
        {
            await ProcesarAudioPttAsync(wavPath, durationSeconds).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (Token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            RegistrarError("VOZ_A_TEXTO_FALLO", ex);
            EmitirEvento(() => EstadoVozATexto?.Invoke(
                "Voz a texto: no se pudo transcribir.", true));
        }
    }

    private async Task ProcesarAudioPttAsync(string wavPath, double durationSeconds)
    {
        var durationText = durationSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        if (!config.AiSttEnabled)
        {
            EmitirEvento(() => MensajeEstado?.Invoke($"Audio grabado: {durationText} s"));
            return;
        }

        var result = await voiceProcessor
            .ProcessAsync(wavPath, durationSeconds, Token)
            .ConfigureAwait(false);
        if (result.LimitReached)
            EmitirEvento(() => MensajeEstado?.Invoke(result.Message));
    }

    private async Task HandleMessage(string user, string message)
    {
        if (EstaCerrandoOCerrado())
            return;

        try
        {
            await chatMessageHandler.HandleChatMessageAsync(
                user, message, Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (Token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            RegistrarError("CHAT_MENSAJE_FALLO", ex);
            EmitirEvento(() => MensajeEstado?.Invoke(
                $"CotorrIA: no se pudo procesar el mensaje ({ex.GetType().Name})"));
        }
    }
}
