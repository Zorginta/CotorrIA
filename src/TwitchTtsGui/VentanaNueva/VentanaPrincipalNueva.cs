using TwitchTtsApp;
using TwitchTtsApp.Ai;
using TwitchTtsApp.Logging;
using TwitchTtsApp.Voice;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class VentanaPrincipalNueva : Form
{
    private readonly AppConfig config;
    private readonly Action guardarConfig;
    private readonly AppLogger? logger;
    private readonly AplicacionBardeador? aplicacion;
    private bool inicioLanzado;
    private bool cierreEnCurso;
    private bool cierrePermitido;
    private bool tamanoGuardado;
    private BandejaSistema? bandeja;
    private Icon? iconoPropio;
    private bool mostrandoDesdeBandeja;
    private bool resolviendoCambios;
    private FormWindowState estadoPrevioNoMinimizado = FormWindowState.Normal;
    private StatusStrip? barraEstado;
    private ToolStripStatusLabel? estadoGlobal;
    private string textoEstadoGlobal = string.Empty;
    private bool eventosHostDesuscritos;

    public VentanaPrincipalNueva(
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
        Func<string, ResultadoCambiosSinGuardar>? confirmarCambios = null,
        ControladorTwitch? controladorTwitch = null,
        Func<IWin32Window?, TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>>? confirmarLoginTwitch = null,
        CancellationToken tokenVidaApp = default,
        Action? limpiarCooldownsIa = null,
        AvisoVozEstado? avisoVoz = null)
    {
        TemaUi.UseDarkTheme = config.UseDarkTheme;
        this.config = config;
        this.guardarConfig = guardarConfig ?? config.Save;
        this.logger = logger;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "CotorrIA";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;
        KeyPreview = true;

        var pantallaActiva = ActiveForm;
        var areaVisible = (pantallaActiva is not null && !pantallaActiva.IsDisposed
            ? Screen.FromControl(pantallaActiva)
            : Screen.PrimaryScreen)?.WorkingArea ?? new Rectangle(0, 0, 1024, 720);
        var tamanoMinimo = LogicalToDeviceUnits(new Size(840, 560));
        var tamanoPorDefecto = LogicalToDeviceUnits(new Size(1040, 700));
        tamanoMinimo = new Size(
            Math.Min(tamanoMinimo.Width, areaVisible.Width),
            Math.Min(tamanoMinimo.Height, areaVisible.Height));
        MinimumSize = tamanoMinimo;
        Size = CalcularTamanoInicial(
            areaVisible,
            tamanoMinimo,
            tamanoPorDefecto,
            config.WindowWidth,
            config.WindowHeight);

        var anchoMenu = LogicalToDeviceUnits(EstilosAjustes.AnchoMenuLogico);
        var anchoBoton = Math.Max(
            LogicalToDeviceUnits(80),
            Math.Max(1, anchoMenu - LogicalToDeviceUnits(12)));

        var menu = new FlowLayoutPanel
        {
            Width = anchoMenu,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            AutoSize = false,
            TabStop = false,
            BackColor = UiColors.Surface,
            Padding = new Padding(0, LogicalToDeviceUnits(12), 0, LogicalToDeviceUnits(12)),
            Margin = Padding.Empty
        };
        var scrollMenu = new ControlScrollDiscord
        {
            Width = anchoMenu,
            Margin = Padding.Empty,
            BackColor = UiColors.Surface
        };
        var pieMenu = new Panel
        {
            Width = anchoMenu,
            BackColor = UiColors.Surface,
            Margin = Padding.Empty
        };
        var fondoMenu = new Panel
        {
            BackColor = UiColors.Surface,
            Margin = Padding.Empty
        };
        fondoMenu.Controls.Add(scrollMenu);
        fondoMenu.Controls.Add(pieMenu);
        var encabezado = new Label
        {
            Text = "CotorrIA",
            AutoSize = false,
            Width = anchoBoton,
            Height = LogicalToDeviceUnits(44),
            Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(8)),
            Padding = new Padding(LogicalToDeviceUnits(16), 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font(Font, FontStyle.Bold),
            BackColor = UiColors.Surface,
            ForeColor = UiColors.Text
        };
        menu.Controls.Add(encabezado);

        var content = new Panel
        {
            BackColor = UiColors.Background,
            Margin = Padding.Empty
        };

        var barraEstadoControl = new StatusStrip
        {
            Name = "barraEstado",
            AutoSize = false,
            Height = LogicalToDeviceUnits(24),
            Dock = DockStyle.None,
            SizingGrip = false,
            BackColor = UiColors.Surface,
            ForeColor = UiColors.Text,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        var estadoGlobalControl = new ToolStripStatusLabel
        {
            Name = "estadoGlobal",
            Text = string.Empty,
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(LogicalToDeviceUnits(12), 0, LogicalToDeviceUnits(12), 0),
            ForeColor = UiColors.Text,
            Margin = Padding.Empty
        };
        barraEstadoControl.Items.Add(estadoGlobalControl);
        barraEstado = barraEstadoControl;
        estadoGlobal = estadoGlobalControl;

        var pestanas = new List<(Button Boton, UserControl Contenido)>();
        var indiceSeleccionado = 0;
        var confirmar = confirmarCambios ??
            (texto => DialogoCambiosSinGuardar.Mostrar(Visible ? this : null, texto));

        void Seleccionar(int indice)
        {
            if (pestanas.Count == 0)
                return;

            indiceSeleccionado = (indice % pestanas.Count + pestanas.Count) % pestanas.Count;
            for (var i = 0; i < pestanas.Count; i++)
            {
                var seleccionada = i == indiceSeleccionado;
                pestanas[i].Contenido.Visible = seleccionada;
                pestanas[i].Boton.BackColor = seleccionada
                    ? UiColors.SelectedNavigation
                    : UiColors.Surface;
                pestanas[i].Boton.ForeColor = seleccionada
                    ? UiColors.Accent
                    : UiColors.Muted;
                pestanas[i].Boton.Invalidate();
            }
        }

        bool HayCambiosEnPestanaActual()
        {
            if (pestanas.Count == 0)
                return false;

            var contenido = pestanas[indiceSeleccionado].Contenido;
            if (contenido is not IPestanaConCambios cambios)
                return false;

            try
            {
                return cambios.HayCambios;
            }
            catch (Exception ex)
            {
                logger?.Log("VENTANA_NUEVA_CAMBIOS", ex.GetType().Name);
                return true;
            }
        }

        bool ResolverCambiosActuales()
        {
            if (pestanas.Count == 0)
                return false;

            var contenido = pestanas[indiceSeleccionado].Contenido;
            if (contenido is not IPestanaConCambios cambios)
                return true;

            bool hayCambios;
            try
            {
                hayCambios = cambios.HayCambios;
            }
            catch (Exception ex)
            {
                logger?.Log("VENTANA_NUEVA_CAMBIOS", ex.GetType().Name);
                return false;
            }

            if (!hayCambios)
                return true;

            var resolviendoAnterior = resolviendoCambios;
            resolviendoCambios = true;
            try
            {
                ResultadoCambiosSinGuardar resultado;
                try
                {
                    resultado = confirmar("Hay cambios sin guardar en esta pestaña.");
                }
                catch (Exception ex)
                {
                    logger?.Log("VENTANA_NUEVA_CONFIRMAR", ex.GetType().Name);
                    return false;
                }

                switch (resultado)
                {
                    case ResultadoCambiosSinGuardar.Guardar:
                        try
                        {
                            return cambios.GuardarCambios();
                        }
                        catch (Exception ex)
                        {
                            logger?.Log("VENTANA_NUEVA_GUARDAR", ex.GetType().Name);
                            return false;
                        }
                    case ResultadoCambiosSinGuardar.Descartar:
                        try
                        {
                            cambios.DescartarCambios();
                            return true;
                        }
                        catch (Exception ex)
                        {
                            logger?.Log("VENTANA_NUEVA_DESCARTAR", ex.GetType().Name);
                            return false;
                        }
                    default:
                        return false;
                }
            }
            finally
            {
                resolviendoCambios = resolviendoAnterior;
            }
        }

        void CerrarDesdeBandeja()
        {
            if (!LogicaBandeja.PuedeCerrarDesdeBandeja(
                    IsDisposed, Disposing, cierreEnCurso, cierrePermitido,
                    resolviendoCambios))
                return;

            if (LogicaBandeja.DebeRestaurarAntesDeConfirmar(
                    Visible,
                    WindowState == FormWindowState.Minimized,
                    HayCambiosEnPestanaActual()))
                MostrarDesdeBandeja();

            Close();
        }

        void IntentarSeleccionar(int indice)
        {
            if (pestanas.Count == 0)
                return;

            var destino = (indice % pestanas.Count + pestanas.Count) % pestanas.Count;
            if (destino == indiceSeleccionado)
                return;

            if (!ResolverCambiosActuales())
                return;

            Seleccionar(destino);
        }

        var avisoVozCompartido = avisoVoz ?? new AvisoVozEstado();
        foreach (var definicion in FabricaPestanas.CrearTodas(
                     config, secret, history, memory, pushToTalk, logger, alGuardarIa, enviarAviso,
                     listarVocesWindows, cargadorOpciones, queue, usageTracker, voiceToAi,
                     guardarConfig, guardarSecret, controladorTwitch, confirmarLoginTwitch,
                     tokenVidaApp: tokenVidaApp,
                     limpiarCooldownsIa: limpiarCooldownsIa,
                     avisoVoz: avisoVozCompartido))
        {
            var contenido = definicion.Contenido;
            contenido.Dock = DockStyle.Fill;
            contenido.Visible = false;
            content.Controls.Add(contenido);

            var boton = BotonesNuevos.Crear(definicion.Titulo, 80);
            boton.AutoSize = false;
            boton.Width = anchoBoton;
            boton.Height = LogicalToDeviceUnits(38);
            boton.MinimumSize = Size.Empty;
            boton.Padding = new Padding(LogicalToDeviceUnits(16), 0, LogicalToDeviceUnits(8), 0);
            boton.Margin = Padding.Empty;
            boton.TextAlign = ContentAlignment.MiddleLeft;
            boton.TabStop = false;
            boton.FlatAppearance.BorderSize = 0;
            boton.BackColor = UiColors.Surface;
            boton.ForeColor = UiColors.Muted;

            var indice = pestanas.Count;
            boton.Click += (_, _) => IntentarSeleccionar(indice);
            boton.Paint += (_, e) =>
            {
                if (!contenido.Visible)
                    return;
                var margenVertical = LogicalToDeviceUnits(9);
                using var indicator = new SolidBrush(UiColors.Accent);
                e.Graphics.FillRectangle(
                    indicator, 0, margenVertical,
                    LogicalToDeviceUnits(3), boton.Height - margenVertical * 2);
            };

            pestanas.Add((boton, contenido));
            menu.Controls.Add(boton);
        }

        var botonTema = BotonesNuevos.Crear("", 80);
        botonTema.AutoSize = false;
        botonTema.Width = anchoBoton;
        botonTema.Height = LogicalToDeviceUnits(38);
        botonTema.MinimumSize = Size.Empty;
        botonTema.Padding = new Padding(
            LogicalToDeviceUnits(16), 0, LogicalToDeviceUnits(8), 0);
        botonTema.Margin = Padding.Empty;
        botonTema.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        botonTema.TextAlign = ContentAlignment.MiddleLeft;
        botonTema.TabStop = false;
        botonTema.FlatAppearance.BorderSize = 0;
        botonTema.BackColor = UiColors.Surface;
        botonTema.ForeColor = UiColors.Muted;
        botonTema.Text = TemaUi.UseDarkTheme ? "Usar tema claro" : "Usar tema oscuro";

        void AplicarTema()
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form.IsDisposed || form.Disposing)
                    continue;
                if (form is VentanaPrincipalNueva
                    or DialogoCambiosSinGuardar
                    or DialogoVinculoTwitch)
                {
                    TemaUi.AplicarTemaVivo(form);
                }
            }

            barraEstadoControl.BackColor = UiColors.Surface;
            barraEstadoControl.ForeColor = UiColors.Text;
            estadoGlobalControl.ForeColor = UiColors.Text;
            barraEstadoControl.Invalidate();
            botonTema.Text = TemaUi.UseDarkTheme ? "Usar tema claro" : "Usar tema oscuro";
            Seleccionar(indiceSeleccionado);
        }

        botonTema.Click += (_, _) =>
            TemaUi.ToggleTheme(this.config, this, AplicarTema, this.guardarConfig);

        var etiquetaVersion = new Label
        {
            Name = "versionAplicacion",
            Text = $"Versión {AppVersion.Current}",
            AutoSize = false,
            Height = LogicalToDeviceUnits(24),
            Padding = new Padding(
                LogicalToDeviceUnits(16) + LogicalToDeviceUnits(4),
                0,
                LogicalToDeviceUnits(8),
                0),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = UiColors.Surface,
            ForeColor = UiColors.Muted,
            Margin = Padding.Empty
        };
        pieMenu.Controls.Add(etiquetaVersion);
        pieMenu.Controls.Add(botonTema);

        menu.Width = anchoMenu;
        menu.Height = menu.GetPreferredSize(new Size(anchoMenu, 0)).Height;
        scrollMenu.Contenido = menu;

        void AjustarAnchoBotones()
        {
            var disponible = scrollMenu.ClientSize.Width;
            if (disponible <= 0)
                disponible = anchoMenu;
            var ancho = Math.Max(
                LogicalToDeviceUnits(80),
                Math.Max(1, disponible - LogicalToDeviceUnits(12)));
            if (encabezado.Width != ancho)
                encabezado.Width = ancho;
            foreach (var pestana in pestanas)
            {
                if (pestana.Boton.Width != ancho)
                    pestana.Boton.Width = ancho;
            }
            var ubicacionPie = CalcularUbicacionPie(
                ancho,
                pieMenu.ClientSize.Height,
                LogicalToDeviceUnits(38),
                LogicalToDeviceUnits(24),
                LogicalToDeviceUnits(12),
                LogicalToDeviceUnits(4));
            if (etiquetaVersion.Bounds != ubicacionPie.Version)
                etiquetaVersion.Bounds = ubicacionPie.Version;
            if (botonTema.Bounds != ubicacionPie.Boton)
                botonTema.Bounds = ubicacionPie.Boton;
        }
        scrollMenu.ClientSizeChanged += (_, _) => AjustarAnchoBotones();
        scrollMenu.DpiChangedAfterParent += (_, _) => AjustarAnchoBotones();
        AjustarAnchoBotones();

        Seleccionar(0);

        KeyDown += (_, e) =>
        {
            if (!e.Control || e.KeyCode != Keys.Tab)
                return;
            IntentarSeleccionar(indiceSeleccionado + (e.Shift ? -1 : 1));
            e.Handled = true;
            e.SuppressKeyPress = true;
        };

        FormClosing += (_, e) =>
        {
            if (cierrePermitido)
                return;

            if (e.CloseReason == CloseReason.WindowsShutDown)
            {
                try
                {
                    aplicacion?.CierreRapidoPorApagado();
                }
                catch (Exception ex)
                {
                    logger?.Log("CIERRE_RAPIDO_FALLO", ex.GetType().Name);
                }
                GuardarTamanoVentana();
                bandeja?.Ocultar();
                cierrePermitido = true;
                return;
            }

            if (cierreEnCurso)
            {
                e.Cancel = true;
                return;
            }

            if (resolviendoCambios)
            {
                e.Cancel = true;
                return;
            }

            if (!ResolverCambiosActuales())
            {
                e.Cancel = true;
                return;
            }

            GuardarTamanoVentana();
            bandeja?.Ocultar();

            if (aplicacion is null)
                return;

            cierreEnCurso = true;
            e.Cancel = true;
            Enabled = false;
            _ = CerrarAplicacionAsync();
        };

        var aplicandoLayout = false;
        void AplicarLayoutVentana()
        {
            if (aplicandoLayout || IsDisposed)
                return;

            aplicandoLayout = true;
            SuspendLayout();
            try
            {
                var ancho = ClientSize.Width;
                var altoBarra = barraEstadoControl.Height;
                var alto = Math.Max(0, ClientSize.Height - altoBarra);
                var anchoMenuActual = LogicalToDeviceUnits(EstilosAjustes.AnchoMenuLogico);
                var anchoBanda = LogicalToDeviceUnits(EstilosAjustes.AnchoBandaContenidoLogico);
                var anchoGrupo = anchoMenuActual + anchoBanda;
                var izquierda = Math.Max(0, (ancho - anchoGrupo) / 2);
                var anchoFondoMenu = izquierda + anchoMenuActual;

                var altoPieMenu = CalcularAltoPie(
                    LogicalToDeviceUnits(38),
                    LogicalToDeviceUnits(24),
                    LogicalToDeviceUnits(12),
                    LogicalToDeviceUnits(8),
                    LogicalToDeviceUnits(4));
                var altoScrollMenu = Math.Max(0, alto - altoPieMenu);
                var xBarraLateral = Math.Max(0, anchoFondoMenu - anchoMenuActual);

                fondoMenu.SetBounds(0, 0, anchoFondoMenu, alto);
                scrollMenu.SetBounds(
                    xBarraLateral, 0, anchoMenuActual, altoScrollMenu);
                pieMenu.SetBounds(
                    xBarraLateral,
                    altoScrollMenu,
                    anchoMenuActual,
                    Math.Min(alto, altoPieMenu));
                AjustarAnchoBotones();
                var xContenido = anchoFondoMenu;
                content.SetBounds(
                    xContenido,
                    0,
                    Math.Max(0, ancho - xContenido),
                    alto);
                barraEstadoControl.SetBounds(0, alto, ancho, altoBarra);
                ActualizarTextoEstadoGlobal();
            }
            finally
            {
                ResumeLayout(false);
                aplicandoLayout = false;
            }
        }

        Controls.Add(content);
        Controls.Add(fondoMenu);
        Controls.Add(barraEstadoControl);
        ClientSizeChanged += (_, _) => AplicarLayoutVentana();
        HandleCreated += (_, _) => AplicarLayoutVentana();
        DpiChanged += (_, _) => AplicarLayoutVentana();
        scrollMenu.DpiChangedAfterParent += (_, _) => AplicarLayoutVentana();
        pieMenu.DpiChangedAfterParent += (_, _) => AplicarLayoutVentana();
        AplicarLayoutVentana();

        iconoPropio = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var icono = iconoPropio ?? SystemIcons.Application;
        Icon = icono;
        bandeja = new BandejaSistema(
            icono, AppVersion.Current, MostrarDesdeBandeja, CerrarDesdeBandeja, logger);
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized)
                estadoPrevioNoMinimizado = WindowState;

            if (LogicaBandeja.DebeOcultarAlMinimizar(
                    mostrandoDesdeBandeja,
                    WindowState == FormWindowState.Minimized,
                    bandeja is { Visible: true },
                    cierreEnCurso,
                    cierrePermitido,
                    resolviendoCambios))
                Hide();
        };
        FormClosed += (_, _) =>
        {
            DesuscribirEventosHost();
            LiberarBandeja();
        };
    }

    public VentanaPrincipalNueva(AplicacionBardeador host)
        : this(
            host.Config, host.Secret, host.History, host.Memory, host.PushToTalk,
            host.Logger,
            alGuardarIa: host.RecargarIa,
            enviarAviso: host.TryEnviarMensajeChat,
            listarVocesWindows: () => host.Engine.GetSpanishWindowsVoices(),
            queue: host.Queue,
            usageTracker: host.UsageTracker,
            voiceToAi: host.VoiceToAi,
            guardarConfig: host.GuardarConfig,
            guardarSecret: host.GuardarSecret,
            controladorTwitch: host.ControladorTwitch,
            confirmarLoginTwitch: DialogoVinculoTwitch.ConfirmarInicioSesionAsync,
            tokenVidaApp: host.Token,
            limpiarCooldownsIa: host.LimpiarCooldownsIa,
            avisoVoz: host.AvisoVoz)
    {
        aplicacion = host;
        SuscribirEventosHost(host);
        StartPosition = FormStartPosition.CenterScreen;
        Load += (_, _) => { _ = IniciarAplicacionAsync(); };
    }

    private void SuscribirEventosHost(AplicacionBardeador host)
    {
        host.MensajeEstado += OnHostMensajeEstado;
        host.RespaldoTtsUsado += OnHostRespaldoTtsUsado;
        host.ErrorReproduccionAudio += OnHostErrorReproduccionAudio;
        host.MensajeChatTwitch += OnHostMensajeChatTwitch;
    }

    private void DesuscribirEventosHost()
    {
        if (eventosHostDesuscritos)
            return;
        eventosHostDesuscritos = true;
        if (aplicacion is null)
            return;
        aplicacion.MensajeEstado -= OnHostMensajeEstado;
        aplicacion.RespaldoTtsUsado -= OnHostRespaldoTtsUsado;
        aplicacion.ErrorReproduccionAudio -= OnHostErrorReproduccionAudio;
        aplicacion.MensajeChatTwitch -= OnHostMensajeChatTwitch;
    }

    private void OnHostMensajeEstado(string texto)
    {
        MostrarEstadoGlobal(texto);
    }

    private void OnHostRespaldoTtsUsado(TtsProvider primary, TtsProvider fallback)
    {
        MostrarEstadoGlobal(CrearTextoRespaldoTts(primary, fallback));
    }

    private void OnHostErrorReproduccionAudio(string tipo)
    {
        MostrarEstadoGlobal($"Audio: no se pudo reproducir ({tipo})");
    }

    private void OnHostMensajeChatTwitch(string message)
    {
        if (!DebeMostrarMensajeChatTwitch(message))
            return;
        MostrarEstadoGlobal(message);
    }

    private static bool DebeMostrarMensajeChatTwitch(string? message)
    {
        if (message is null)
            return false;
        if (string.Equals(message, "Twitch: desconectado", StringComparison.Ordinal))
            return false;
        if (message.StartsWith("Twitch: conectando a #", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Twitch: conectado a #", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private static string CrearTextoRespaldoTts(TtsProvider primary, TtsProvider fallback) =>
        $"CotorrIA: cuota de {NombreProveedor(primary)} agotada; se usó {NombreProveedor(fallback)}.";

    private static string NombreProveedor(TtsProvider provider) =>
        provider switch
        {
            TtsProvider.FishAudio => "Fish Audio",
            TtsProvider.ElevenLabs => "ElevenLabs",
            TtsProvider.TtsMonster => "TTS.Monster",
            _ => "Proveedor"
        };

    private void MostrarEstadoGlobal(string? texto)
    {
        if (eventosHostDesuscritos || IsDisposed || Disposing)
            return;
        var mensaje = texto ?? string.Empty;
        if (InvokeRequired)
        {
            if (!IsHandleCreated)
                return;
            try
            {
                BeginInvoke((MethodInvoker)(() => AplicarEstadoGlobal(mensaje)));
            }
            catch (InvalidOperationException)
            {
            }
            return;
        }

        AplicarEstadoGlobal(mensaje);
    }

    private void AplicarEstadoGlobal(string mensaje)
    {
        if (eventosHostDesuscritos || IsDisposed || Disposing)
            return;
        textoEstadoGlobal = mensaje;
        ActualizarTextoEstadoGlobal();
    }

    private void ActualizarTextoEstadoGlobal()
    {
        var barra = barraEstado;
        var etiqueta = estadoGlobal;
        if (barra is null || etiqueta is null || barra.IsDisposed || etiqueta.IsDisposed)
            return;
        var anchoDisponible = barra.ClientSize.Width
            - barra.Padding.Horizontal
            - etiqueta.Padding.Horizontal;
        etiqueta.Text = RecortarTextoEstado(textoEstadoGlobal, etiqueta.Font, anchoDisponible);
    }

    private static string RecortarTextoEstado(string? texto, Font fuente, int anchoDisponible)
    {
        if (string.IsNullOrEmpty(texto))
            return string.Empty;
        var linea = texto
            .Replace("\r\n", " ")
            .Replace('\r', ' ')
            .Replace('\n', ' ');
        if (anchoDisponible <= 0)
            return string.Empty;

        const TextFormatFlags banderas =
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (MedirTextoEstado(linea, fuente, banderas) <= anchoDisponible)
            return linea;

        const string sufijo = "...";
        if (MedirTextoEstado(sufijo, fuente, banderas) > anchoDisponible)
            return string.Empty;

        var bajo = 0;
        var alto = linea.Length;
        while (bajo < alto)
        {
            var medio = (bajo + alto + 1) / 2;
            var candidato = linea[..medio].TrimEnd() + sufijo;
            if (MedirTextoEstado(candidato, fuente, banderas) <= anchoDisponible)
                bajo = medio;
            else
                alto = medio - 1;
        }
        return bajo > 0
            ? linea[..bajo].TrimEnd() + sufijo
            : sufijo;
    }

    private static int MedirTextoEstado(
        string texto, Font fuente, TextFormatFlags banderas) =>
        TextRenderer.MeasureText(
            texto, fuente, new Size(int.MaxValue, int.MaxValue), banderas).Width;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TemaUi.ApplyWindowTheme(this);
    }

    private async Task IniciarAplicacionAsync()
    {
        if (inicioLanzado || aplicacion is null)
            return;
        inicioLanzado = true;

        try
        {
            var resultado = await aplicacion.IniciarAsync();
            if (resultado.PuertoOcupado
                && !resultado.Cancelado
                && !aplicacion.Token.IsCancellationRequested
                && !IsDisposed
                && !Disposing)
            {
                MessageBox.Show(
                    this,
                    $"No se pudo iniciar el servidor local porque el puerto {aplicacion.Config.Port} ya está ocupado. " +
                    "Cerrá la otra instancia o aplicación que lo esté usando y volvé a abrir la aplicación.\n\n" +
                    "El resto de la app seguirá funcionando, pero el panel local y la salida para OBS " +
                    "no estarán disponibles.",
                    "Puerto local ocupado",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            logger?.Log("INICIO_VENTANA_FALLO", ex.GetType().Name);
        }
    }

    private async Task CerrarAplicacionAsync()
    {
        await Task.Yield();
        try
        {
            if (aplicacion is not null)
                await aplicacion.CerrarAsync();
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                cierrePermitido = true;
                Close();
            }
        }
    }

    private void MostrarDesdeBandeja()
    {
        if (IsDisposed || Disposing)
            return;
        mostrandoDesdeBandeja = true;
        try
        {
            var oculta = !Visible;
            var minimizada = WindowState == FormWindowState.Minimized;
            var restaurarEstado = LogicaBandeja.DebeRestaurarEstadoAlMostrar(
                oculta, minimizada);
            var destino = LogicaBandeja.DebeMaximizarAlMostrar(
                    oculta, minimizada,
                    estadoPrevioNoMinimizado == FormWindowState.Maximized)
                ? FormWindowState.Maximized
                : FormWindowState.Normal;

            if (oculta)
                Show();
            if (restaurarEstado)
                WindowState = destino;
            Activate();
        }
        catch (Exception ex)
        {
            logger?.Log("BANDEJA_MOSTRAR_FALLO", ex.GetType().Name);
        }
        finally
        {
            mostrandoDesdeBandeja = false;
        }
    }

    private void GuardarTamanoVentana()
    {
        if (tamanoGuardado)
            return;

        tamanoGuardado = true;
        var ultimoTamano = ObtenerTamanoVentana(WindowState, Size, RestoreBounds);
        IntentarGuardarTamano(config, guardarConfig, ultimoTamano, logger);
    }

    private static Size CalcularTamanoInicial(
        Rectangle areaVisible,
        Size tamanoMinimo,
        Size tamanoPorDefecto,
        int anchoGuardado,
        int altoGuardado)
    {
        var baseTamano = anchoGuardado > 0 && altoGuardado > 0
            ? new Size(anchoGuardado, altoGuardado)
            : tamanoPorDefecto;
        var anchoMaximo = Math.Max(tamanoMinimo.Width, areaVisible.Width);
        var altoMaximo = Math.Max(tamanoMinimo.Height, areaVisible.Height);
        return new Size(
            Math.Clamp(baseTamano.Width, tamanoMinimo.Width, anchoMaximo),
            Math.Clamp(baseTamano.Height, tamanoMinimo.Height, altoMaximo));
    }

    private static Size ObtenerTamanoVentana(
        FormWindowState estado,
        Size tamanoNormal,
        Rectangle boundsRestauracion) =>
        estado == FormWindowState.Normal ? tamanoNormal : boundsRestauracion.Size;

    private static int CalcularAltoPie(
        int altoBotonTema,
        int altoVersion,
        int margenInferior,
        int separacionSuperior,
        int separacionVersion) =>
        separacionSuperior + altoBotonTema + separacionVersion +
        altoVersion + margenInferior;

    private static (Rectangle Boton, Rectangle Version) CalcularUbicacionPie(
        int ancho,
        int altoPie,
        int altoBotonTema,
        int altoVersion,
        int margenInferior,
        int separacionVersion)
    {
        var yVersion = Math.Max(0, altoPie - margenInferior - altoVersion);
        var yBoton = Math.Max(0, yVersion - separacionVersion - altoBotonTema);
        return (
            new Rectangle(0, yBoton, ancho, altoBotonTema),
            new Rectangle(0, yVersion, ancho, altoVersion));
    }

    private static void IntentarGuardarTamano(
        AppConfig config,
        Action guardarConfig,
        Size ultimoTamano,
        AppLogger? logger)
    {
        if (ultimoTamano.Width <= 0 || ultimoTamano.Height <= 0)
            return;

        try
        {
            config.WindowWidth = ultimoTamano.Width;
            config.WindowHeight = ultimoTamano.Height;
            guardarConfig();
        }
        catch (Exception ex)
        {
            logger?.Log("VENTANA_GUARDAR_FALLO", ex.GetType().Name);
        }
    }

    private void LiberarBandeja()
    {
        var b = bandeja;
        bandeja = null;
        if (b is not null)
        {
            try
            {
                b.Dispose();
            }
            catch (Exception ex)
            {
                logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
            }
        }
        try
        {
            Icon = null;
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
        var propio = iconoPropio;
        iconoPropio = null;
        if (propio is not null)
        {
            try
            {
                propio.Dispose();
            }
            catch (Exception ex)
            {
                logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DesuscribirEventosHost();
            try
            {
                LiberarBandeja();
            }
            catch (Exception ex)
            {
                logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
            }
        }
        base.Dispose(disposing);
    }
}
