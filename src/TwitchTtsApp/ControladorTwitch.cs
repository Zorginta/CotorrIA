namespace TwitchTtsApp;

public enum OperacionTwitch
{
    Ninguna,
    IniciandoSesion,
    Reconectando,
    Desconectando
}

public enum ErrorTwitch
{
    Ninguno,
    GuardarConfig,
    InicioSesion,
    GuardarCredenciales,
    Chat,
    Canjes
}

public enum ResultadoTwitch
{
    Ok,
    YaVinculado,
    Ocupado,
    Cancelado,
    Detenido,
    ErrorGuardarConfig,
    ErrorInicioSesion,
    ErrorGuardarCredenciales,
    ErrorChat,
    ErrorCanjes
}

public sealed record EstadoTwitch(
    long Version,
    bool Vinculado,
    EstadoChatTwitch Chat,
    OperacionTwitch Operacion,
    ErrorTwitch Error,
    string Canal,
    string Usuario);

public sealed class ControladorTwitch
{
    private readonly AppConfig config;
    private readonly AppConfig.AwsSecret secret;
    private readonly IChatTwitchCompartido chat;
    private readonly ICanjesTwitchCompartidos canjes;
    private readonly IInicioSesionTwitch inicioSesion;
    private readonly Action guardarConfig;
    private readonly Action<AppConfig.AwsSecret> guardarSecret;
    private readonly SemaphoreSlim compuerta = new(1, 1);
    private readonly object estadoLock = new();
    private readonly object detencionLock = new();
    private EstadoTwitch estadoActual;
    private CancellationTokenSource? operacionCts;
    private bool detenido;
    private Task? detencion;

    public ControladorTwitch(
        AppConfig config,
        AppConfig.AwsSecret secret,
        IChatTwitchCompartido chat,
        ICanjesTwitchCompartidos canjes,
        IInicioSesionTwitch inicioSesion,
        Action guardarConfig,
        Action<AppConfig.AwsSecret> guardarSecret)
    {
        this.config = config;
        this.secret = secret;
        this.chat = chat;
        this.canjes = canjes;
        this.inicioSesion = inicioSesion;
        this.guardarConfig = guardarConfig;
        this.guardarSecret = guardarSecret;

        estadoActual = new EstadoTwitch(
            0,
            TieneTokens(secret),
            EstadoChatTwitch.Desconocido,
            OperacionTwitch.Ninguna,
            ErrorTwitch.Ninguno,
            NormalizarCanal(config.TwitchChannel),
            secret.TwitchUsername ?? "");
        chat.EstadoCambiado += OnChatEstadoCambiado;
    }

    public EstadoTwitch EstadoActual => Volatile.Read(ref estadoActual);

    public event Action<EstadoTwitch>? EstadoCambiado;

    public async Task<ResultadoTwitch> ConectarAsync(
        Func<TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>> confirmar,
        CancellationToken cancellationToken)
    {
        if (EstaDetenido())
            return ResultadoTwitch.Detenido;
        if (cancellationToken.IsCancellationRequested)
            return ResultadoTwitch.Cancelado;
        if (!await compuerta.WaitAsync(0).ConfigureAwait(false))
            return ResultadoTwitch.Ocupado;

        try
        {
            if (EstaDetenido())
                return ResultadoTwitch.Detenido;
            if (cancellationToken.IsCancellationRequested)
                return ResultadoTwitch.Cancelado;
            if (TieneTokens(secret))
                return ResultadoTwitch.YaVinculado;

            return await EjecutarConCompuertaAsync(
                OperacionTwitch.IniciandoSesion,
                cancellationToken,
                token => ConectarCoreAsync(confirmar, token))
                .ConfigureAwait(false);
        }
        finally
        {
            compuerta.Release();
        }
    }

    public Task<ResultadoTwitch> DesconectarAsync(CancellationToken cancellationToken) =>
        EjecutarOperacionAsync(
            OperacionTwitch.Desconectando,
            cancellationToken,
            _ => DesconectarCoreAsync());

    public Task<ResultadoTwitch> ReconectarAsync(CancellationToken cancellationToken) =>
        EjecutarOperacionAsync(
            OperacionTwitch.Reconectando,
            cancellationToken,
            ReconectarCoreAsync);

    public Task<ResultadoTwitch> ReconectarCanjesAsync(CancellationToken cancellationToken) =>
        EjecutarOperacionAsync(
            OperacionTwitch.Reconectando,
            cancellationToken,
            ReconectarCanjesCoreAsync);

    public Task DetenerAsync()
    {
        TaskCompletionSource<bool> completion;
        lock (detencionLock)
        {
            if (detencion is not null)
                return detencion;
            completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            detencion = completion.Task;
        }

        _ = DetenerCoreAsync(completion);
        return completion.Task;
    }

    private async Task<ResultadoTwitch> EjecutarOperacionAsync(
        OperacionTwitch operacion,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<ResultadoTwitch>> cuerpo)
    {
        if (EstaDetenido())
            return ResultadoTwitch.Detenido;
        if (cancellationToken.IsCancellationRequested)
            return ResultadoTwitch.Cancelado;

        if (!await compuerta.WaitAsync(0).ConfigureAwait(false))
            return ResultadoTwitch.Ocupado;

        try
        {
            return await EjecutarConCompuertaAsync(operacion, cancellationToken, cuerpo)
                .ConfigureAwait(false);
        }
        finally
        {
            compuerta.Release();
        }
    }

    private async Task<ResultadoTwitch> EjecutarConCompuertaAsync(
        OperacionTwitch operacion,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<ResultadoTwitch>> cuerpo)
    {
        CancellationTokenSource? cts = null;
        try
        {
            lock (estadoLock)
            {
                if (detenido)
                    return ResultadoTwitch.Detenido;
            }
            if (cancellationToken.IsCancellationRequested)
                return ResultadoTwitch.Cancelado;

            cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (estadoLock)
            {
                if (detenido)
                    return ResultadoTwitch.Detenido;
                operacionCts = cts;
            }

            CambiarEstado(e => e with
            {
                Operacion = operacion,
                Error = ErrorTwitch.Ninguno,
                Vinculado = TieneTokens(secret),
                Usuario = secret.TwitchUsername ?? "",
                Canal = NormalizarCanal(config.TwitchChannel)
            });

            return await cuerpo(cts.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (estadoLock)
            {
                if (ReferenceEquals(operacionCts, cts))
                    operacionCts = null;
            }
            cts?.Dispose();
        }
    }

    private async Task<ResultadoTwitch> ConectarCoreAsync(
        Func<TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>> confirmar,
        CancellationToken operacionToken)
    {
        var error = ErrorTwitch.Ninguno;
        var resultado = ResultadoTwitch.Ok;
        try
        {
            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                guardarConfig();
            }
            catch (Exception)
            {
                error = ErrorTwitch.GuardarConfig;
                resultado = ResultadoTwitch.ErrorGuardarConfig;
                return resultado;
            }

            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            TwitchOAuthService.DeviceLogin device;
            try
            {
                device = await inicioSesion
                    .BeginDeviceLoginAsync(operacionToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                error = ErrorTwitch.InicioSesion;
                resultado = ResultadoTwitch.ErrorInicioSesion;
                return resultado;
            }

            bool confirmado;
            Task<bool>? tareaConfirmacion = null;
            try
            {
                tareaConfirmacion = confirmar(device, operacionToken);
                if (tareaConfirmacion is null)
                    throw new InvalidOperationException();
                confirmado = await tareaConfirmacion
                    .WaitAsync(operacionToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                if (tareaConfirmacion is not null)
                    ObservarTarea(tareaConfirmacion);
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                if (tareaConfirmacion is not null)
                {
                    if (tareaConfirmacion.IsFaulted)
                        _ = tareaConfirmacion.Exception;
                    else if (!tareaConfirmacion.IsCompleted)
                        ObservarTarea(tareaConfirmacion);
                }
                error = ErrorTwitch.InicioSesion;
                resultado = ResultadoTwitch.ErrorInicioSesion;
                return resultado;
            }

            if (!confirmado)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                _ = await inicioSesion
                    .CompleteDeviceLoginAsync(device, operacionToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                error = ErrorTwitch.InicioSesion;
                resultado = ResultadoTwitch.ErrorInicioSesion;
                return resultado;
            }

            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                await chat.ReconnectAsync(operacionToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                error = ErrorTwitch.Chat;
            }

            if (operacionToken.IsCancellationRequested)
            {
                error = ErrorTwitch.Ninguno;
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                await canjes.ReconnectAsync(operacionToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                error = ErrorTwitch.Ninguno;
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                // Los canjes TTS ya no forman parte del resultado de la conexión.
            }

            resultado = error == ErrorTwitch.Ninguno
                ? ResultadoTwitch.Ok
                : ResultadoDeError(error);
            return resultado;
        }
        finally
        {
            if (resultado == ResultadoTwitch.Cancelado)
                error = ErrorTwitch.Ninguno;
            CerrarOperacion(error);
        }
    }

    private async Task<ResultadoTwitch> DesconectarCoreAsync()
    {
        var errorChat = false;
        var errorGuardar = false;
        var habiaCredenciales = TieneCredenciales(secret);

        try
        {
            await canjes.StopAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
        }

        try
        {
            chat.Stop();
        }
        catch (Exception)
        {
            errorChat = true;
        }

        secret.TwitchAccessToken = "";
        secret.TwitchRefreshToken = "";
        secret.TwitchUsername = "";

        if (habiaCredenciales)
        {
            try
            {
                guardarSecret(secret);
            }
            catch (Exception)
            {
                errorGuardar = true;
            }
        }

        var error = ErrorTwitch.Ninguno;
        if (errorGuardar)
            error = ErrorTwitch.GuardarCredenciales;
        else if (errorChat)
            error = ErrorTwitch.Chat;

        CerrarOperacion(error, chatDesconectado: true);
        return ResultadoDeError(error);
    }

    private async Task<ResultadoTwitch> ReconectarCoreAsync(CancellationToken operacionToken)
    {
        var error = ErrorTwitch.Ninguno;
        var resultado = ResultadoTwitch.Ok;
        try
        {
            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                await chat.ReconnectAsync(operacionToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                error = ErrorTwitch.Chat;
            }

            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                await canjes.ReconnectAsync(operacionToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                // Los canjes TTS ya no forman parte del resultado de la conexión.
            }

            resultado = error == ErrorTwitch.Ninguno
                ? ResultadoTwitch.Ok
                : ResultadoDeError(error);
            return resultado;
        }
        finally
        {
            if (resultado == ResultadoTwitch.Cancelado)
                error = ErrorTwitch.Ninguno;
            CerrarOperacion(error);
        }
    }

    private async Task<ResultadoTwitch> ReconectarCanjesCoreAsync(
        CancellationToken operacionToken)
    {
        var error = ErrorTwitch.Ninguno;
        var resultado = ResultadoTwitch.Ok;
        try
        {
            if (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }

            try
            {
                await canjes.ReconnectAsync(operacionToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operacionToken.IsCancellationRequested)
            {
                resultado = ResultadoTwitch.Cancelado;
                return resultado;
            }
            catch (Exception)
            {
                error = ErrorTwitch.Canjes;
                resultado = ResultadoTwitch.ErrorCanjes;
                return resultado;
            }

            return resultado;
        }
        finally
        {
            if (resultado == ResultadoTwitch.Cancelado)
                error = ErrorTwitch.Ninguno;
            CerrarOperacion(error);
        }
    }

    private async Task DetenerCoreAsync(TaskCompletionSource<bool> completion)
    {
        try
        {
            CancellationTokenSource? activa;
            lock (estadoLock)
            {
                detenido = true;
                activa = operacionCts;
            }
            try
            {
                activa?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            await compuerta.WaitAsync().ConfigureAwait(false);
            try
            {
                try
                {
                    await canjes.StopAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                }

                try
                {
                    chat.Stop();
                }
                catch (Exception)
                {
                }
            }
            finally
            {
                compuerta.Release();
            }

            CambiarEstado(e => e with
            {
                Operacion = OperacionTwitch.Ninguna,
                Error = ErrorTwitch.Ninguno,
                Chat = EstadoChatTwitch.Desconectado,
                Vinculado = TieneTokens(secret),
                Usuario = secret.TwitchUsername ?? "",
                Canal = NormalizarCanal(config.TwitchChannel)
            });
        }
        catch (Exception)
        {
        }
        finally
        {
            completion.TrySetResult(true);
        }
    }

    private void CerrarOperacion(ErrorTwitch error, bool chatDesconectado = false)
    {
        CambiarEstado(e =>
        {
            var errorFinal = error;
            if (errorFinal == ErrorTwitch.Ninguno &&
                e.Error == ErrorTwitch.Chat &&
                e.Chat == EstadoChatTwitch.Error)
            {
                errorFinal = ErrorTwitch.Chat;
            }

            return e with
            {
                Operacion = OperacionTwitch.Ninguna,
                Error = errorFinal,
                Chat = chatDesconectado ? EstadoChatTwitch.Desconectado : e.Chat,
                Vinculado = TieneTokens(secret),
                Usuario = secret.TwitchUsername ?? "",
                Canal = NormalizarCanal(config.TwitchChannel)
            };
        });
    }

    private void OnChatEstadoCambiado(CambioEstadoChatTwitch cambio)
    {
        CambiarEstado(e =>
        {
            var error = e.Error;
            if (cambio.Estado == EstadoChatTwitch.Error)
                error = ErrorTwitch.Chat;
            else if (cambio.Estado == EstadoChatTwitch.Conectado &&
                     error == ErrorTwitch.Chat)
                error = ErrorTwitch.Ninguno;

            var canal = string.IsNullOrWhiteSpace(cambio.Canal)
                ? e.Canal
                : NormalizarCanal(cambio.Canal);
            return e with
            {
                Chat = cambio.Estado,
                Error = error,
                Canal = canal,
                Vinculado = TieneTokens(secret),
                Usuario = secret.TwitchUsername ?? ""
            };
        });
    }

    private EstadoTwitch CambiarEstado(Func<EstadoTwitch, EstadoTwitch> cambio)
    {
        EstadoTwitch nuevo;
        Action<EstadoTwitch>? manejadores;
        lock (estadoLock)
        {
            var actual = estadoActual;
            var propuesto = cambio(actual);
            if (propuesto with { Version = actual.Version } == actual)
                return actual;

            nuevo = propuesto with { Version = actual.Version + 1 };
            estadoActual = nuevo;
            manejadores = EstadoCambiado;
        }

        if (manejadores is not null)
        {
            foreach (var manejador in manejadores.GetInvocationList())
            {
                try
                {
                    ((Action<EstadoTwitch>)manejador)(nuevo);
                }
                catch
                {
                }
            }
        }

        return nuevo;
    }

    private bool EstaDetenido()
    {
        lock (estadoLock)
        {
            return detenido;
        }
    }

    private static void ObservarTarea(Task tarea)
    {
        _ = tarea.ContinueWith(
            static t => { _ = t.Exception; },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted |
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static ResultadoTwitch ResultadoDeError(ErrorTwitch error) => error switch
    {
        ErrorTwitch.GuardarConfig => ResultadoTwitch.ErrorGuardarConfig,
        ErrorTwitch.InicioSesion => ResultadoTwitch.ErrorInicioSesion,
        ErrorTwitch.GuardarCredenciales => ResultadoTwitch.ErrorGuardarCredenciales,
        ErrorTwitch.Chat => ResultadoTwitch.ErrorChat,
        ErrorTwitch.Canjes => ResultadoTwitch.ErrorCanjes,
        _ => ResultadoTwitch.Ok
    };

    private static bool TieneTokens(AppConfig.AwsSecret secret) =>
        !string.IsNullOrWhiteSpace(secret.TwitchAccessToken) ||
        !string.IsNullOrWhiteSpace(secret.TwitchRefreshToken);

    private static bool TieneCredenciales(AppConfig.AwsSecret secret) =>
        !string.IsNullOrWhiteSpace(secret.TwitchAccessToken) ||
        !string.IsNullOrWhiteSpace(secret.TwitchRefreshToken) ||
        !string.IsNullOrWhiteSpace(secret.TwitchUsername);

    private static string NormalizarCanal(string? canal) =>
        string.IsNullOrWhiteSpace(canal) ? "" : canal.Trim().TrimStart('#');
}
