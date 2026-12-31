using TwitchTtsApp;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class SeccionTwitch : UserControl
{
    private readonly AppConfig config;
    private readonly ControladorTwitch controladorTwitch;
    private readonly Func<IWin32Window?, TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>>
        confirmarLogin;
    private readonly Action guardarConfig;
    private readonly CancellationToken tokenVidaApp;
    private readonly AppLogger? logger;
    private readonly Action? solicitarRecalculo;
    private readonly CancellationTokenSource cancellation = new();
    private readonly object estadoLock = new();
    private readonly ColumnaAjustes columna = new();
    private readonly Label estadoConexion = new();
    private readonly Label estadoAccion = new();
    private readonly Button botonConexion;
    private readonly CampoTexto canalTwitch = new();
    private readonly Button guardarTwitch;
    private DatosTwitch datosGuardados;
    private bool sincronizandoControles;
    private EstadoTwitch? estadoPendiente;
    private long ultimaVersionAplicada = -1;
    private int operacionEnCurso;
    private int suscripto;

    public SeccionTwitch(
        AppConfig config,
        ControladorTwitch controladorTwitch,
        Func<IWin32Window?, TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>> confirmarLogin,
        Func<CancellationToken, Task<ResultadoCooldownTwitch>>? refrescarCooldown = null,
        Func<string, AppConfig.RewardCooldownMode, int, CancellationToken, Task>? actualizarCooldown = null,
        Action? guardarConfig = null,
        CancellationToken tokenVidaApp = default,
        AppLogger? logger = null,
        Action? solicitarRecalculo = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.controladorTwitch = controladorTwitch
            ?? throw new ArgumentNullException(nameof(controladorTwitch));
        this.confirmarLogin = confirmarLogin
            ?? throw new ArgumentNullException(nameof(confirmarLogin));
        _ = refrescarCooldown;
        _ = actualizarCooldown;
        this.guardarConfig = guardarConfig ?? config.Save;
        this.tokenVidaApp = tokenVidaApp;
        this.logger = logger;
        this.solicitarRecalculo = solicitarRecalculo;

        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;

        columna.Dock = DockStyle.Top;
        columna.Padding = Padding.Empty;
        columna.Margin = Padding.Empty;
        columna.BackColor = UiColors.Background;

        var estilos = new EstilosAjustes(this);

        var titulo = new Label
        {
            Text = "Twitch",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(6))
        };

        estadoConexion.Name = "estadoConexionTwitch";
        estadoConexion.AutoSize = false;
        estadoConexion.Height = Escalar(24);
        estadoConexion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        estadoConexion.AutoEllipsis = true;
        estadoConexion.TextAlign = ContentAlignment.MiddleLeft;
        estadoConexion.ForeColor = UiColors.Muted;
        estadoConexion.BackColor = Color.Transparent;
        estadoConexion.Margin = new Padding(0, 0, 0, Escalar(8));

        botonConexion = BotonesNuevos.Crear("Conectar Twitch");
        botonConexion.Name = "conectarTwitch";
        botonConexion.AutoSize = false;
        botonConexion.Height = Escalar(32);
        botonConexion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        botonConexion.Margin = new Padding(0, 0, 0, Escalar(8));
        botonConexion.Click += async (_, _) => await AlternarConexionAsync();

        estadoAccion.Name = "estadoAccionTwitch";
        estadoAccion.AutoSize = false;
        estadoAccion.Height = Escalar(24);
        estadoAccion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        estadoAccion.AutoEllipsis = true;
        estadoAccion.TextAlign = ContentAlignment.MiddleLeft;
        estadoAccion.ForeColor = UiColors.Muted;
        estadoAccion.BackColor = Color.Transparent;
        estadoAccion.Margin = Padding.Empty;

        canalTwitch.Name = "canalTwitch";
        ConfigurarTexto(canalTwitch);

        guardarTwitch = BotonesNuevos.Crear("Guardar y reconectar");
        guardarTwitch.Name = "guardarTwitch";
        guardarTwitch.AutoSize = false;
        guardarTwitch.Height = Escalar(32);
        guardarTwitch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        guardarTwitch.Margin = new Padding(0, Escalar(4), 0, Escalar(8));
        guardarTwitch.Click += async (_, _) => await GuardarYReconectarAsync();

        Label CrearEtiquetaSimple(string texto) => new()
        {
            Text = texto,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        Label CrearTituloSeccion(string texto) => new()
        {
            Text = texto,
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(6))
        };

        void AgregarAyuda(string texto) => columna.AgregarSuelto(new Label
        {
            Text = texto,
            AutoSize = true,
            ForeColor = UiColors.Muted,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(10))
        });

        void AgregarBloque(string etiqueta, Control control) =>
            columna.AgregarBloque(CrearEtiquetaSimple(etiqueta), control, 4, 6);

        columna.AgregarSuelto(estilos.CrearSeparador());
        columna.AgregarSuelto(titulo);
        columna.AgregarSuelto(estadoConexion);
        columna.AgregarSuelto(botonConexion);

        columna.AgregarSuelto(estilos.CrearSeparador());
        columna.AgregarSuelto(CrearTituloSeccion("Chat"));
        AgregarBloque("Canal", canalTwitch);
        AgregarAyuda("Nombre del canal de Twitch cuyo chat se va a leer.");

        columna.AgregarSuelto(guardarTwitch);
        guardarTwitch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        columna.AgregarSuelto(estadoAccion);

        estadoConexion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        botonConexion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        estadoAccion.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(columna);
        columna.FinalizarConstruccion();
        Height = columna.Height;

        columna.SizeChanged += (_, _) =>
        {
            if (IsDisposed || Disposing)
                return;
            if (Height == columna.Height)
                return;
            Height = columna.Height;
            solicitarRecalculo?.Invoke();
        };

        canalTwitch.TextChanged += (_, _) => AlCambiarControl();

        sincronizandoControles = true;
        try
        {
            AplicarDatosAControles(LeerDatosCanal(config.TwitchChannel));
        }
        finally
        {
            sincronizandoControles = false;
        }
        datosGuardados = LeerDatosControles();
        ActualizarHabilitacionControles();

        controladorTwitch.EstadoCambiado += RecibirEstadoTwitch;
        Interlocked.Exchange(ref suscripto, 1);
        AplicarEstadoTwitch(controladorTwitch.EstadoActual);
    }

    public bool HayCambios =>
        !LeerDatosControles().Equals(datosGuardados);

    public bool GuardarCambios()
    {
        if (IsDisposed || Disposing)
            return true;

        if (!TryIniciarOperacion())
        {
            MostrarEstadoAccion(
                "Ya hay una operación en curso.",
                UiColors.Warning);
            return false;
        }

        ActualizarHabilitacionControles();
        if (!Guardar())
        {
            LiberarOperacion();
            return false;
        }

        _ = EjecutarPostGuardadoAsync(false);
        return true;
    }

    public void DescartarCambios()
    {
        if (IsDisposed || Disposing)
            return;

        AplicarDatosAControles(datosGuardados);
        MostrarEstadoAccion("", UiColors.Muted);
    }

    internal async Task AlternarConexionAsync()
    {
        if (IsDisposed || Disposing)
            return;

        if (!TryIniciarOperacion())
            return;

        ActualizarHabilitacionControles();
        var propietario = FindForm();
        await AlternarConexionCoreAsync(propietario);
    }

    private async Task AlternarConexionCoreAsync(IWin32Window? propietario)
    {
        try
        {
            CancellationToken token;
            try
            {
                token = cancellation.Token;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            var estado = controladorTwitch.EstadoActual;
            var vinculado = estado.Vinculado || estado.Chat == EstadoChatTwitch.Conectado;
            if (vinculado)
            {
                var resultado = await controladorTwitch.DesconectarAsync(token);
                MostrarResultadoDesconexion(resultado);
            }
            else
            {
                if (!Guardar())
                    return;

                MostrarEstadoAccion("", UiColors.Muted);
                var resultado = await controladorTwitch.ConectarAsync(
                    (device, deviceToken) => confirmarLogin(propietario, device, deviceToken),
                    token);
                MostrarResultadoConexion(resultado);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            logger?.Log("TWITCH_ACCION", ex.GetType().Name);
            MostrarEstadoAccion(
                "No se pudo completar la operación.",
                UiColors.Error);
        }
        finally
        {
            Interlocked.Exchange(ref operacionEnCurso, 0);
            if (!IsDisposed && !Disposing)
            {
                if (InvokeRequired)
                {
                    EncolarEnUi(() =>
                    {
                        AplicarEstadoTwitch(controladorTwitch.EstadoActual);
                        ActualizarHabilitacionControles();
                    });
                }
                else
                {
                    AplicarEstadoTwitch(controladorTwitch.EstadoActual);
                    ActualizarHabilitacionControles();
                }
            }
        }
    }

    private async Task GuardarYReconectarAsync()
    {
        if (IsDisposed || Disposing)
            return;

        if (!TryIniciarOperacion())
        {
            MostrarEstadoAccion(
                "Ya hay una operación en curso.",
                UiColors.Warning);
            return;
        }

        ActualizarHabilitacionControles();
        if (!Guardar())
        {
            LiberarOperacion();
            return;
        }

        await EjecutarPostGuardadoAsync(true);
    }

    private async Task EjecutarPostGuardadoAsync(bool esBotonGuardarYReconectar)
    {
        try
        {
            var estado = controladorTwitch.EstadoActual;
            if (!estado.Vinculado && estado.Chat != EstadoChatTwitch.Conectado)
            {
                MostrarEstadoAccion("Guardado.", UiColors.Success);
                return;
            }

            var resultado = await controladorTwitch.ReconectarAsync(tokenVidaApp);
            if (IsDisposed || Disposing)
                return;

            switch (resultado)
            {
                case ResultadoTwitch.Ok:
                case ResultadoTwitch.YaVinculado:
                    MostrarEstadoAccion(
                        esBotonGuardarYReconectar
                            ? "Guardado y reconectado."
                            : "Guardado.",
                        UiColors.Success);
                    break;
                case ResultadoTwitch.Ocupado:
                    MostrarEstadoAccion(
                        "Guardado; ya hay una operación en curso.",
                        UiColors.Warning);
                    break;
                case ResultadoTwitch.Cancelado:
                case ResultadoTwitch.Detenido:
                    MostrarEstadoAccion("Guardado.", UiColors.Muted);
                    break;
                default:
                    logger?.Log("TWITCH_RECONECTAR", resultado.ToString());
                    MostrarEstadoAccion(
                        "Guardado, pero no se pudo reconectar.",
                        UiColors.Warning);
                    break;
            }
        }
        catch (OperationCanceledException) when (tokenVidaApp.IsCancellationRequested)
        {
            MostrarEstadoAccion("Guardado.", UiColors.Muted);
        }
        catch (Exception ex)
        {
            logger?.Log("TWITCH_RECONECTAR", ex.GetType().Name);
            MostrarEstadoAccion(
                "Guardado, pero no se pudo reconectar.",
                UiColors.Warning);
        }
        finally
        {
            Interlocked.Exchange(ref operacionEnCurso, 0);
            if (!IsDisposed && !Disposing)
                ActualizarHabilitacionControles();
        }
    }

    private bool Guardar()
    {
        var datos = LeerDatosControles();
        var canalAnterior = config.TwitchChannel;
        config.TwitchChannel = datos.Canal;
        try
        {
            guardarConfig();
        }
        catch (Exception ex)
        {
            config.TwitchChannel = canalAnterior;
            logger?.Log("TWITCH_GUARDAR", ex.GetType().Name);
            MostrarEstadoAccion(
                "No se pudo guardar la configuración.",
                UiColors.Error);
            return false;
        }

        AplicarDatosAControles(datos);
        datosGuardados = datos;
        ActualizarHabilitacionControles();
        MostrarEstadoAccion("Guardado.", UiColors.Success);
        return true;
    }

    private bool TryIniciarOperacion() =>
        !IsDisposed && !Disposing &&
        Interlocked.CompareExchange(ref operacionEnCurso, 1, 0) == 0;

    private void LiberarOperacion()
    {
        Interlocked.Exchange(ref operacionEnCurso, 0);
        if (!IsDisposed && !Disposing)
            ActualizarHabilitacionControles();
    }

    private DatosTwitch LeerDatosControles() => LeerDatosCanal(canalTwitch.Text);

    private static DatosTwitch LeerDatosCanal(string canal) => new DatosTwitch(
        canal,
        "",
        0,
        false,
        "",
        1,
        AppConfig.RewardCooldownMode.None,
        60).Normalizar();

    private void AplicarDatosAControles(DatosTwitch datos)
    {
        var normalizados = datos.Normalizar();
        sincronizandoControles = true;
        try
        {
            canalTwitch.Text = normalizados.Canal;
        }
        finally
        {
            sincronizandoControles = false;
        }
        ActualizarHabilitacionControles();
    }

    private void AlCambiarControl()
    {
        if (sincronizandoControles || IsDisposed || Disposing)
            return;
        ActualizarHabilitacionControles();
    }

    private void ActualizarHabilitacionControles()
    {
        if (IsDisposed || Disposing)
            return;

        var operacion = Volatile.Read(ref operacionEnCurso) != 0;
        var estado = controladorTwitch.EstadoActual;
        var controladorOcupado =
            estado.Operacion != OperacionTwitch.Ninguna ||
            estado.Chat == EstadoChatTwitch.Conectando;
        var bloqueado = operacion || controladorOcupado;
        var editable = !bloqueado;

        canalTwitch.Enabled = editable;
        guardarTwitch.Enabled = editable;
        botonConexion.Enabled = !bloqueado;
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

    private void RecibirEstadoTwitch(EstadoTwitch estado)
    {
        if (IsDisposed || Disposing)
            return;

        lock (estadoLock)
        {
            if (estadoPendiente is null || estado.Version >= estadoPendiente.Version)
                estadoPendiente = estado;
        }

        if (!IsHandleCreated)
            return;

        EncolarEnUi(AplicarEstadoPendiente);
    }

    private void AplicarEstadoPendiente()
    {
        EstadoTwitch? estado;
        lock (estadoLock)
        {
            estado = estadoPendiente;
            estadoPendiente = null;
        }

        if (estado is not null)
            AplicarEstadoTwitch(estado);
    }

    private void EncolarEnUi(Action accion)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;

        if (!InvokeRequired)
        {
            EjecutarEnUiSeguro(accion);
            return;
        }

        try
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                if (IsDisposed || Disposing)
                    return;
                EjecutarEnUiSeguro(accion);
            }));
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void EjecutarEnUiSeguro(Action accion)
    {
        try
        {
            accion();
        }
        catch (Exception ex)
        {
            logger?.Log("TWITCH_ESTADO", ex.GetType().Name);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        EstadoTwitch estado;
        lock (estadoLock)
        {
            if (estadoPendiente is not null)
            {
                estado = estadoPendiente;
                estadoPendiente = null;
            }
            else
            {
                estado = controladorTwitch.EstadoActual;
            }
        }

        AplicarEstadoTwitch(estado);
    }

    private void AplicarEstadoTwitch(EstadoTwitch estado)
    {
        if (IsDisposed || Disposing)
            return;
        if (estado.Version < ultimaVersionAplicada)
            return;
        ultimaVersionAplicada = estado.Version;

        var conectando = estado.Operacion == OperacionTwitch.IniciandoSesion
            || estado.Chat == EstadoChatTwitch.Conectando;
        var desconectando = estado.Operacion == OperacionTwitch.Desconectando;
        var conectado = estado.Chat == EstadoChatTwitch.Conectado;
        var vinculado = estado.Vinculado || conectado;

        botonConexion.Text = conectando
            ? "Conectando Twitch..."
            : desconectando
                ? "Desconectando Twitch..."
                : vinculado
                    ? "Desconectar Twitch"
                    : "Conectar Twitch";
        var esPrimario = !vinculado || conectado;
        botonConexion.Tag = conectado
            ? "connected"
            : vinculado ? "secondary" : "primary";
        botonConexion.BackColor = esPrimario
            ? UiColors.Accent
            : UiColors.RaisedSurface;
        botonConexion.ForeColor = esPrimario
            ? UiColors.PrimaryText
            : UiColors.Text;
        botonConexion.FlatAppearance.BorderSize = esPrimario ? 0 : 1;
        botonConexion.FlatAppearance.BorderColor = esPrimario
            ? UiColors.Accent
            : UiColors.Border;
        botonConexion.FlatAppearance.MouseOverBackColor = esPrimario
            ? UiColors.AccentHover
            : UiColors.SelectedNavigation;
        botonConexion.FlatAppearance.MouseDownBackColor = esPrimario
            ? UiColors.AccentHover
            : UiColors.SelectedNavigation;
        ActualizarHabilitacionControles();

        var (texto, color) = DescribirEstado(estado);
        ActualizarLabel(estadoConexion, texto, color);
    }

    private static (string Texto, Color Color) DescribirEstado(EstadoTwitch estado)
    {
        var conectando = estado.Operacion == OperacionTwitch.IniciandoSesion
            || estado.Chat == EstadoChatTwitch.Conectando;
        var desconectando = estado.Operacion == OperacionTwitch.Desconectando;
        var conectado = estado.Chat == EstadoChatTwitch.Conectado;
        var vinculado = estado.Vinculado || conectado;

        if (desconectando)
            return ("Desconectando...", UiColors.Muted);

        if (conectando)
        {
            if (estado.Chat == EstadoChatTwitch.Conectando &&
                !string.IsNullOrWhiteSpace(estado.Canal))
                return ($"Conectando a #{estado.Canal}", UiColors.Muted);
            return ("Conectando...", UiColors.Muted);
        }

        if (conectado)
        {
            var texto = string.IsNullOrWhiteSpace(estado.Canal)
                ? "Conectado"
                : $"Conectado a #{estado.Canal}";
            if (!string.IsNullOrWhiteSpace(estado.Usuario))
                texto += $" como @{estado.Usuario}";
            return (texto, UiColors.Success);
        }

        if (estado.Chat == EstadoChatTwitch.SinCanal)
            return ("Configurá el canal", UiColors.Warning);

        if (estado.Chat == EstadoChatTwitch.SinSesion)
            return ("Conectá tu cuenta", UiColors.Warning);

        if (estado.Chat == EstadoChatTwitch.Error)
            return ("No se pudo conectar al chat", UiColors.Error);

        if (vinculado)
        {
            var texto = "Cuenta vinculada";
            if (!string.IsNullOrWhiteSpace(estado.Usuario))
                texto += $" como @{estado.Usuario}";
            return ($"{texto}; sin conexión al chat", UiColors.Warning);
        }

        if (estado.Chat == EstadoChatTwitch.Desconectado)
            return ("Desconectado", UiColors.Muted);

        return ("Sin vincular", UiColors.Muted);
    }

    private void MostrarResultadoConexion(ResultadoTwitch resultado)
    {
        if (IsDisposed || Disposing)
            return;

        var (texto, color) = resultado switch
        {
            ResultadoTwitch.Ok => ("Cuenta conectada.", UiColors.Success),
            ResultadoTwitch.YaVinculado => (
                "La cuenta ya estaba vinculada.", UiColors.Muted),
            ResultadoTwitch.Cancelado => ("Conexión cancelada.", UiColors.Muted),
            ResultadoTwitch.Detenido => (
                "La conexión está detenida.", UiColors.Muted),
            ResultadoTwitch.Ocupado => (
                "Ya hay una operación en curso.", UiColors.Warning),
            ResultadoTwitch.ErrorGuardarConfig => (
                "No se pudo guardar la configuración.", UiColors.Error),
            ResultadoTwitch.ErrorInicioSesion => (
                "No se pudo vincular la cuenta.", UiColors.Error),
            ResultadoTwitch.ErrorGuardarCredenciales => (
                "No se pudo guardar la sesión.", UiColors.Error),
            ResultadoTwitch.ErrorChat or ResultadoTwitch.ErrorCanjes => (
                "Cuenta vinculada, pero falló la conexión.", UiColors.Warning),
            _ => ("No se pudo conectar Twitch.", UiColors.Error)
        };
        MostrarEstadoAccion(texto, color);
    }

    private void MostrarResultadoDesconexion(ResultadoTwitch resultado)
    {
        if (IsDisposed || Disposing)
            return;

        var (texto, color) = resultado switch
        {
            ResultadoTwitch.Ok => ("Twitch desconectado.", UiColors.Success),
            ResultadoTwitch.ErrorGuardarCredenciales => (
                "Se cerró la conexión, pero no se pudieron borrar las credenciales locales.",
                UiColors.Warning),
            ResultadoTwitch.ErrorChat or ResultadoTwitch.ErrorCanjes => (
                "No se pudo desconectar Twitch.", UiColors.Error),
            ResultadoTwitch.Ocupado => (
                "Ya hay una operación en curso.", UiColors.Warning),
            ResultadoTwitch.Cancelado => (
                "Desconexión cancelada.", UiColors.Muted),
            ResultadoTwitch.Detenido => (
                "La conexión está detenida.", UiColors.Muted),
            _ => ("No se pudo desconectar Twitch.", UiColors.Error)
        };
        MostrarEstadoAccion(texto, color);
    }

    private void MostrarEstadoAccion(string texto, Color color)
    {
        if (IsDisposed || Disposing)
            return;
        ActualizarLabel(estadoAccion, texto, color);
    }

    private void ActualizarLabel(Label label, string texto, Color color)
    {
        if (label.IsDisposed)
            return;
        if (string.Equals(label.Text, texto, StringComparison.Ordinal) &&
            label.ForeColor == color)
            return;

        label.Text = texto;
        label.ForeColor = color;
        if (!IsDisposed && !Disposing && !columna.IsDisposed)
        {
            columna.Recalcular();
            solicitarRecalculo?.Invoke();
        }
    }

    private int Escalar(int pixelesLogicos) => LogicalToDeviceUnits(pixelesLogicos);

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref suscripto, 0) == 1)
        {
            controladorTwitch.EstadoCambiado -= RecibirEstadoTwitch;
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
}
