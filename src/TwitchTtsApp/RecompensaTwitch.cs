namespace TwitchTtsApp;

public sealed record DatosTwitch(
    string Canal,
    string Comando,
    int CooldownSegundos,
    bool ChannelPointsActivado,
    string TituloRecompensa,
    int CostoRecompensa,
    AppConfig.RewardCooldownMode ModoCooldownRecompensa,
    int SegundosCooldownRecompensa)
{
    public static DatosTwitch DesdeConfig(AppConfig config) => new(
        config.TwitchChannel,
        config.Command,
        config.CooldownSeconds,
        config.TwitchChannelPointsEnabled,
        config.TwitchTtsRewardTitle,
        config.TwitchTtsRewardCost,
        config.TwitchTtsRewardCooldownMode,
        config.TwitchTtsRewardCooldownSeconds);

    public DatosTwitch Normalizar() => new(
        string.IsNullOrWhiteSpace(Canal) ? "" : Canal.Trim().TrimStart('#'),
        string.IsNullOrWhiteSpace(Comando) ? "" : Comando.Trim(),
        Math.Clamp(CooldownSegundos, 0, 3600),
        ChannelPointsActivado,
        string.IsNullOrWhiteSpace(TituloRecompensa) ? "" : TituloRecompensa.Trim(),
        Math.Clamp(CostoRecompensa, 1, 1_000_000_000),
        Enum.IsDefined(ModoCooldownRecompensa)
            ? ModoCooldownRecompensa
            : AppConfig.RewardCooldownMode.None,
        Math.Clamp(SegundosCooldownRecompensa, 1, 3600));
}

public enum EstadoGuardadoTwitch
{
    Ok,
    ComandoVacio,
    ErrorGuardado
}

public sealed record ResultadoGuardarCamposTwitch(
    EstadoGuardadoTwitch Estado,
    DatosTwitch Datos,
    string? TipoError = null);

public enum EstadoCooldownTwitch
{
    NoConfigurado,
    Actualizado,
    Error
}

public sealed record ResultadoCooldownTwitch(
    EstadoCooldownTwitch Estado,
    AppConfig.RewardCooldownMode Modo,
    int Segundos,
    bool AdvertenciaGlobalNoAplicado,
    string? TipoError = null)
{
    public static ResultadoCooldownTwitch NoConfigurado { get; } = new(
        EstadoCooldownTwitch.NoConfigurado,
        AppConfig.RewardCooldownMode.None,
        0,
        false);

    public static ResultadoCooldownTwitch Error(string? tipoError = null) => new(
        EstadoCooldownTwitch.Error,
        AppConfig.RewardCooldownMode.None,
        0,
        false,
        tipoError);

    public static ResultadoCooldownTwitch Actualizado(
        AppConfig.RewardCooldownMode modo,
        int segundos,
        bool advertenciaGlobalNoAplicado) => new(
        EstadoCooldownTwitch.Actualizado,
        modo,
        segundos,
        advertenciaGlobalNoAplicado);
}

public sealed record ResultadoAplicarTwitch(
    bool Cancelado,
    bool ErrorCooldown,
    ResultadoTwitch Reconexion,
    string? TipoErrorCooldown = null,
    string? TipoErrorReconexion = null);

public enum EstadoCrearRecompensaTwitch
{
    Ok,
    YaCreada,
    NoActivada,
    Error
}

public sealed record ResultadoCrearRecompensaTwitch(
    EstadoCrearRecompensaTwitch Estado,
    TwitchTtsReward? Recompensa,
    ResultadoTwitch Reconexion,
    string? TipoError = null);

public static class RecompensaTwitch
{
    public static void EscribirCamposEnConfig(AppConfig config, DatosTwitch datos) =>
        AsignarCampos(config, datos.Normalizar());

    public static ResultadoGuardarCamposTwitch GuardarCampos(
        AppConfig config,
        DatosTwitch datos,
        Action guardarConfig)
    {
        var normalizados = datos.Normalizar();
        if (string.IsNullOrWhiteSpace(normalizados.Comando))
            return new ResultadoGuardarCamposTwitch(
                EstadoGuardadoTwitch.ComandoVacio, normalizados);

        var anteriores = DatosTwitch.DesdeConfig(config);
        AsignarCampos(config, normalizados);
        try
        {
            guardarConfig();
            return new ResultadoGuardarCamposTwitch(
                EstadoGuardadoTwitch.Ok, normalizados);
        }
        catch (Exception ex)
        {
            AsignarCampos(config, anteriores);
            return new ResultadoGuardarCamposTwitch(
                EstadoGuardadoTwitch.ErrorGuardado, normalizados, ex.GetType().Name);
        }
    }

    public static async Task<ResultadoAplicarTwitch> AplicarEnTwitchAsync(
        AppConfig config,
        DatosTwitch datos,
        Func<string, AppConfig.RewardCooldownMode, int, CancellationToken, Task> actualizarCooldown,
        Func<CancellationToken, Task<ResultadoTwitch>> reconectar,
        CancellationToken cancellationToken)
    {
        var normalizados = datos.Normalizar();
        var errorCooldown = false;
        string? tipoErrorCooldown = null;

        if (normalizados.ChannelPointsActivado &&
            !string.IsNullOrWhiteSpace(config.TwitchTtsRewardId))
        {
            try
            {
                await actualizarCooldown(
                    config.TwitchTtsRewardId,
                    normalizados.ModoCooldownRecompensa,
                    normalizados.SegundosCooldownRecompensa,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new ResultadoAplicarTwitch(
                    true, false, ResultadoTwitch.Cancelado);
            }
            catch (Exception ex)
            {
                errorCooldown = true;
                tipoErrorCooldown = ex.GetType().Name;
            }
        }

        if (cancellationToken.IsCancellationRequested)
            return new ResultadoAplicarTwitch(
                true, errorCooldown, ResultadoTwitch.Cancelado, tipoErrorCooldown);

        ResultadoTwitch reconexion;
        string? tipoErrorReconexion = null;
        try
        {
            reconexion = await reconectar(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ResultadoAplicarTwitch(
                true, errorCooldown, ResultadoTwitch.Cancelado,
                tipoErrorCooldown, tipoErrorReconexion);
        }
        catch (Exception ex)
        {
            reconexion = ResultadoTwitch.ErrorChat;
            tipoErrorReconexion = ex.GetType().Name;
        }

        return new ResultadoAplicarTwitch(
            false, errorCooldown, reconexion,
            tipoErrorCooldown, tipoErrorReconexion);
    }

    public static async Task<ResultadoCooldownTwitch> RefrescarCooldownAsync(
        AppConfig config,
        Func<string, CancellationToken, Task<TwitchTtsRewardCooldown>> consultarCooldown,
        CancellationToken cancellationToken)
    {
        if (!config.TwitchChannelPointsEnabled ||
            string.IsNullOrWhiteSpace(config.TwitchTtsRewardId))
            return ResultadoCooldownTwitch.NoConfigurado;

        try
        {
            var actual = await consultarCooldown(
                config.TwitchTtsRewardId, cancellationToken);
            var modo = config.TwitchTtsRewardCooldownMode;
            var segundos = config.TwitchTtsRewardCooldownSeconds;

            if (actual.IsGlobalEnabled)
            {
                if (actual.GlobalCooldownSeconds is < 1 or > 3600)
                    return ResultadoCooldownTwitch.Error(nameof(InvalidOperationException));
                modo = AppConfig.RewardCooldownMode.Global;
                segundos = actual.GlobalCooldownSeconds;
            }

            var advertencia = !actual.IsGlobalEnabled &&
                modo == AppConfig.RewardCooldownMode.Global;
            return ResultadoCooldownTwitch.Actualizado(modo, segundos, advertencia);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ResultadoCooldownTwitch.Error(ex.GetType().Name);
        }
    }

    public static async Task<ResultadoCrearRecompensaTwitch> CrearRecompensaAsync(
        AppConfig config,
        DatosTwitch datos,
        Action guardarConfig,
        Func<string, int, AppConfig.RewardCooldownMode, int, CancellationToken, Task<TwitchTtsReward>> crearRecompensa,
        Func<CancellationToken, Task<ResultadoTwitch>> reconectarCanjes,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(config.TwitchTtsRewardId))
            return new ResultadoCrearRecompensaTwitch(
                EstadoCrearRecompensaTwitch.YaCreada, null, ResultadoTwitch.Ok);

        var normalizados = datos.Normalizar();
        if (!normalizados.ChannelPointsActivado)
            return new ResultadoCrearRecompensaTwitch(
                EstadoCrearRecompensaTwitch.NoActivada, null, ResultadoTwitch.Ok);

        try
        {
            config.TwitchChannel = normalizados.Canal;
            config.TwitchTtsRewardTitle = normalizados.TituloRecompensa;
            config.TwitchTtsRewardCost = normalizados.CostoRecompensa;
            config.TwitchTtsRewardCooldownMode = normalizados.ModoCooldownRecompensa;
            config.TwitchTtsRewardCooldownSeconds = normalizados.SegundosCooldownRecompensa;
            config.TwitchChannelPointsEnabled = true;
            guardarConfig();

            var reward = await crearRecompensa(
                config.TwitchTtsRewardTitle,
                config.TwitchTtsRewardCost,
                config.TwitchTtsRewardCooldownMode,
                config.TwitchTtsRewardCooldownSeconds,
                cancellationToken);
            config.TwitchTtsRewardId = reward.Id;
            config.TwitchTtsRewardTitle = reward.Title;
            config.TwitchTtsRewardCost = reward.Cost;
            guardarConfig();

            var reconexion = await reconectarCanjes(cancellationToken);
            return new ResultadoCrearRecompensaTwitch(
                EstadoCrearRecompensaTwitch.Ok, reward, reconexion);
        }
        catch (Exception ex)
        {
            return new ResultadoCrearRecompensaTwitch(
                EstadoCrearRecompensaTwitch.Error, null, ResultadoTwitch.Ok, ex.GetType().Name);
        }
    }

    private static void AsignarCampos(AppConfig config, DatosTwitch datos)
    {
        config.TwitchChannel = datos.Canal;
        config.TwitchChannelPointsEnabled = datos.ChannelPointsActivado;
        config.TwitchTtsRewardTitle = datos.TituloRecompensa;
        config.TwitchTtsRewardCost = datos.CostoRecompensa;
        config.TwitchTtsRewardCooldownMode = datos.ModoCooldownRecompensa;
        config.TwitchTtsRewardCooldownSeconds = datos.SegundosCooldownRecompensa;
        config.Command = datos.Comando;
        config.CooldownSeconds = datos.CooldownSegundos;
    }
}
