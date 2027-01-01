using System.Diagnostics;
using System.Globalization;
using System.Text;
using TwitchTtsApp;
using TwitchTtsApp.Actualizaciones;
using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaInicio : UserControl, IPestanaConCambios
{
    private const string TextoConsumoNoDisponible =
        "Consumo de voz este mes: no disponible.";
    private const string TextoSonandoVacio = "Sonando: nada.";
    private const string TextoEsperaVacio = "En espera: nada.";
    private const int MaxItemsEspera = 10;

    private readonly TtsUsageTracker? usageTracker;
    private readonly ColumnaAjustes columna;
    private readonly Label consumoInicio;
    private readonly Label avisoVozInicio;
    private readonly LinkLabel avisoVersionInicio;
    private readonly AvisoVozEstado? avisoVozEstado;
    private int avisoVozPendiente;
    private readonly SeccionTwitch? seccionTwitch;
    private readonly AppLogger? logger;
    private readonly TtsQueue? cola;
    private readonly Action? limpiarCooldownsIa;
    private readonly Label? colaSonando;
    private readonly Label? colaEspera;
    private readonly Button? botonPausa;
    private readonly CancellationToken tokenVidaApp;
    private int suscriptoCola;
    private int colaPendiente;
    private int comprobacionVersionIniciada;
    private int comprobacionVersionCancelada;
    private CancellationTokenSource? ctsComprobacion;
    private string? urlVersionDisponible;

    public PestanaInicio(
        TtsUsageTracker? usageTracker = null,
        ControladorTwitch? controladorTwitch = null,
        Func<IWin32Window?, TwitchOAuthService.DeviceLogin, CancellationToken, Task<bool>>? confirmarLoginTwitch = null,
        AppLogger? logger = null,
        AppConfig? config = null,
        Action? guardarConfig = null,
        CancellationToken tokenVidaApp = default,
        TtsQueue? cola = null,
        Action? limpiarCooldownsIa = null,
        AvisoVozEstado? avisoVoz = null)
    {
        this.usageTracker = usageTracker;
        this.logger = logger;
        this.cola = cola;
        this.limpiarCooldownsIa = limpiarCooldownsIa;
        this.tokenVidaApp = tokenVidaApp;
        avisoVozEstado = avisoVoz;
        BackColor = UiColors.Background;
        ForeColor = UiColors.Text;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var scroll = new ControlScrollDiscord
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };

        columna = new ColumnaAjustes
        {
            Dock = DockStyle.Top,
            Padding = new Padding(Escalar(16), Escalar(12), Escalar(16), Escalar(12)),
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };

        var titulo = new Label
        {
            Text = "Inicio",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(6))
        };

        consumoInicio = new Label
        {
            Name = "consumoInicio",
            Text = TextoConsumoNoDisponible,
            AutoSize = false,
            Height = Escalar(28),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Escalar(10))
        };

        avisoVozInicio = new Label
        {
            Name = "avisoVozInicio",
            Text = string.Empty,
            AutoSize = false,
            Visible = false,
            Width = 1,
            Height = 0,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiColors.Warning,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        avisoVersionInicio = new LinkLabel
        {
            Name = "avisoVersionInicio",
            Text = string.Empty,
            AutoSize = false,
            Visible = false,
            Width = 1,
            Height = 0,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            LinkColor = UiColors.Accent,
            ActiveLinkColor = UiColors.AccentHover,
            VisitedLinkColor = UiColors.Accent,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        avisoVersionInicio.LinkClicked += (_, _) => AbrirEnlaceVersion();

        columna.AgregarSuelto(titulo);
        columna.AgregarSuelto(consumoInicio);
        consumoInicio.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        columna.AgregarSuelto(avisoVozInicio);
        columna.AgregarSuelto(avisoVersionInicio);

        if (controladorTwitch is not null)
        {
            var configTwitch = config
                ?? throw new ArgumentNullException(nameof(config));
            var confirmar = confirmarLoginTwitch
                ?? throw new ArgumentNullException(nameof(confirmarLoginTwitch));
            seccionTwitch = new SeccionTwitch(
                configTwitch,
                controladorTwitch,
                confirmar,
                guardarConfig: guardarConfig ?? configTwitch.Save,
                tokenVidaApp: tokenVidaApp,
                logger: logger,
                solicitarRecalculo: () => columna.Recalcular());
            seccionTwitch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            columna.AgregarSuelto(seccionTwitch);
            seccionTwitch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }

        if (cola is not null)
        {
            var estilosCola = new EstilosAjustes(this);
            columna.AgregarSuelto(estilosCola.CrearSeparador());

            var tituloCola = new Label
            {
                Text = "Cola",
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = UiColors.Text,
                BackColor = Color.Transparent,
                Margin = new Padding(0, Escalar(2), 0, Escalar(6))
            };
            columna.AgregarSuelto(tituloCola);

            var labelSonando = new Label
            {
                Name = "colaSonando",
                Text = TextoSonandoVacio,
                UseMnemonic = false,
                AutoSize = true,
                ForeColor = UiColors.Text,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 0, 0, Escalar(4))
            };
            columna.AgregarSuelto(labelSonando);
            labelSonando.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            var labelEspera = new Label
            {
                Name = "colaEspera",
                Text = TextoEsperaVacio,
                UseMnemonic = false,
                AutoSize = true,
                ForeColor = UiColors.Text,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 0, 0, Escalar(8))
            };
            columna.AgregarSuelto(labelEspera);
            labelEspera.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            var filaBotones = new TableLayoutPanel
            {
                AutoSize = false,
                Height = Escalar(32),
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, Escalar(4)),
                Padding = Padding.Empty,
                BackColor = UiColors.Background,
                Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
            filaBotones.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            filaBotones.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            filaBotones.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
            filaBotones.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Button CrearBotonCola(string texto, Padding margen)
            {
                var boton = BotonesNuevos.Crear(texto);
                boton.AutoSize = false;
                boton.Height = Escalar(32);
                boton.Margin = margen;
                boton.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                return boton;
            }

            var botonSaltar = CrearBotonCola(
                "Saltar", new Padding(0, 0, Escalar(6), 0));
            var botonPausaLocal = CrearBotonCola(
                "Pausar", new Padding(0, 0, Escalar(6), 0));
            var botonLimpiar = CrearBotonCola(
                "Limpiar cola y cooldowns", Padding.Empty);

            filaBotones.Controls.Add(botonSaltar, 0, 0);
            filaBotones.Controls.Add(botonPausaLocal, 1, 0);
            filaBotones.Controls.Add(botonLimpiar, 2, 0);

            columna.AgregarSuelto(filaBotones);
            filaBotones.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            colaSonando = labelSonando;
            colaEspera = labelEspera;
            botonPausa = botonPausaLocal;

            botonSaltar.Click += (_, _) => EjecutarAccionCola(cola.Skip);
            botonPausaLocal.Click += (_, _) => EjecutarAccionCola(cola.TogglePause);
            botonLimpiar.Click += (_, _) =>
            {
                EjecutarAccionCola(cola.Clear);
                var limpiar = limpiarCooldownsIa;
                if (limpiar is not null)
                    EjecutarAccionCola(limpiar);
                ActualizarCola();
            };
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
                out _);
            if (columna.Padding == paddingColumna)
                return;

            aplicandoAlineacion = true;
            try
            {
                columna.Padding = paddingColumna;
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
        Controls.Add(root);

        columna.FinalizarConstruccion();
        AjustarAlineacion();

        if (cola is not null)
        {
            cola.Cambio += RecibirCambioCola;
            Interlocked.Exchange(ref suscriptoCola, 1);
        }

        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                ActualizarConsumo();
                ActualizarCola();
            }
        };

        ActualizarConsumo();
        ActualizarCola();
        if (avisoVozEstado is not null)
            avisoVozEstado.Cambio += RecibirCambioAvisoVoz;
        AplicarAvisoVoz();
    }

    public bool HayCambios => seccionTwitch?.HayCambios ?? false;

    public bool GuardarCambios() => seccionTwitch?.GuardarCambios() ?? true;

    public void DescartarCambios() => seccionTwitch?.DescartarCambios();

    private int Escalar(int pixelesLogicos) => LogicalToDeviceUnits(pixelesLogicos);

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
        if (IsDisposed || Disposing || columna.IsDisposed || avisoVozInicio.IsDisposed)
            return;

        var texto = avisoVozEstado?.Texto;
        var visible = !string.IsNullOrWhiteSpace(texto);
        avisoVozInicio.Visible = visible;
        avisoVozInicio.Text = visible ? texto : string.Empty;
        if (visible)
        {
            var ancho = columna.ClientSize.Width - columna.Padding.Horizontal;
            if (ancho <= 0)
                ancho = ClientSize.Width - Padding.Horizontal;
            if (ancho <= 0)
                ancho = Escalar(400);
            var medida = TextRenderer.MeasureText(
                texto,
                avisoVozInicio.Font,
                new Size(Math.Max(1, ancho), int.MaxValue),
                TextFormatFlags.WordBreak);
            avisoVozInicio.Height = Math.Max(Escalar(28), medida.Height + Escalar(12));
        }
        else
        {
            avisoVozInicio.Height = 0;
        }
        columna.Recalcular();
    }

    internal void ActualizarConsumo()
    {
        if (IsDisposed || Disposing || columna.IsDisposed || consumoInicio.IsDisposed)
            return;

        if (usageTracker is null)
        {
            consumoInicio.Text = TextoConsumoNoDisponible;
        }
        else
        {
            try
            {
                var resumen = usageTracker.GetSummary();
                var caracteres = resumen.Sum(item => item.MonthCharacters);
                var solicitudes = resumen.Sum(item => item.MonthRequests);
                consumoInicio.Text = string.Format(
                    CultureInfo.CurrentCulture,
                    "Consumo de voz este mes: {0:N0} caracteres / {1:N0} solicitudes.",
                    caracteres,
                    solicitudes);
            }
            catch (Exception)
            {
                consumoInicio.Text = TextoConsumoNoDisponible;
            }
        }

        columna.Recalcular();
    }

    internal void ActualizarCola()
    {
        var colaActual = cola;
        var labelSonando = colaSonando;
        var labelEspera = colaEspera;
        var boton = botonPausa;
        if (colaActual is null || labelSonando is null ||
            labelEspera is null || boton is null)
            return;
        if (IsDisposed || Disposing || columna.IsDisposed ||
            labelSonando.IsDisposed || labelEspera.IsDisposed || boton.IsDisposed)
            return;

        TtsItem? actual;
        IReadOnlyCollection<TtsItem> pendientes;
        bool pausada;
        try
        {
            actual = colaActual.Current;
            pendientes = colaActual.Items;
            pausada = colaActual.IsPaused;
        }
        catch (Exception ex)
        {
            logger?.Log("COLA_INICIO", ex.GetType().Name);
            return;
        }

        var textoSonando = actual is null
            ? pausada
                ? "En pausa."
                : TextoSonandoVacio
            : pausada
                ? $"En pausa: {actual.User}: {actual.Text}"
                : $"Sonando: {actual.User}: {actual.Text}";
        var textoEspera = ConstruirTextoEspera(pendientes);

        var cambioLabel = false;
        if (!string.Equals(labelSonando.Text, textoSonando, StringComparison.Ordinal))
        {
            labelSonando.Text = textoSonando;
            cambioLabel = true;
        }
        if (!string.Equals(labelEspera.Text, textoEspera, StringComparison.Ordinal))
        {
            labelEspera.Text = textoEspera;
            cambioLabel = true;
        }

        var textoBoton = pausada ? "Reanudar" : "Pausar";
        if (!string.Equals(boton.Text, textoBoton, StringComparison.Ordinal))
            boton.Text = textoBoton;

        if (cambioLabel && !columna.IsDisposed)
            columna.Recalcular();
    }

    private static string ConstruirTextoEspera(IReadOnlyCollection<TtsItem> items)
    {
        if (items.Count == 0)
            return TextoEsperaVacio;

        var builder = new StringBuilder();
        builder.Append("En espera (").Append(items.Count).Append("):");
        var mostrados = 0;
        foreach (var item in items)
        {
            if (mostrados >= MaxItemsEspera)
                break;
            builder.AppendLine();
            builder.Append("  - ").Append(item.User).Append(": ").Append(item.Text);
            mostrados++;
        }
        if (items.Count > mostrados)
        {
            builder.AppendLine();
            builder.Append("  ... y ").Append(items.Count - mostrados).Append(" más.");
        }
        return builder.ToString();
    }

    private void RecibirCambioCola()
    {
        if (IsDisposed || Disposing)
            return;
        if (!IsHandleCreated)
            return;
        if (!InvokeRequired)
        {
            ActualizarColaSeguro();
            return;
        }
        if (Interlocked.Exchange(ref colaPendiente, 1) == 1)
            return;

        try
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                Interlocked.Exchange(ref colaPendiente, 0);
                if (IsDisposed || Disposing)
                    return;
                ActualizarColaSeguro();
            }));
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref colaPendiente, 0);
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref colaPendiente, 0);
        }
    }

    private void ActualizarColaSeguro()
    {
        try
        {
            ActualizarCola();
        }
        catch (Exception ex)
        {
            logger?.Log("COLA_INICIO", ex.GetType().Name);
        }
    }

    private void EjecutarAccionCola(Action accion)
    {
        if (IsDisposed || Disposing)
            return;
        try
        {
            accion();
        }
        catch (Exception ex)
        {
            logger?.Log("COLA_INICIO", ex.GetType().Name);
        }
    }

    private void IniciarComprobacionVersion()
    {
        if (Interlocked.Exchange(ref comprobacionVersionIniciada, 1) != 0)
            return;
        if (IsDisposed || Disposing)
            return;

        var cts = CancellationTokenSource.CreateLinkedTokenSource(tokenVidaApp);
        Interlocked.Exchange(ref ctsComprobacion, cts);
        _ = ComprobarVersionAsync(cts);
    }

    private async Task ComprobarVersionAsync(CancellationTokenSource cts)
    {
        try
        {
            var comprobador = new ComprobadorActualizaciones();
            var resultado = await comprobador.ComprobarAsync(cts.Token);
            AplicarResultadoVersion(resultado);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            if (Volatile.Read(ref comprobacionVersionCancelada) == 0)
                logger?.Log("ACTUALIZACION_FALLO", "ERROR");
        }
        finally
        {
            Interlocked.CompareExchange(ref ctsComprobacion, null, cts);
            cts.Dispose();
        }
    }

    private void AplicarResultadoVersion(ResultadoActualizacion resultado)
    {
        if (Volatile.Read(ref comprobacionVersionCancelada) != 0 ||
            IsDisposed || Disposing)
        {
            return;
        }

        if (resultado.Estado == EstadoActualizacion.Fallo)
        {
            logger?.Log("ACTUALIZACION_FALLO", CodigoFalloVersion(resultado.Motivo));
            return;
        }
        if (resultado.Estado != EstadoActualizacion.Disponible)
            return;

        if (!IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke((MethodInvoker)(() => AplicarResultadoVersion(resultado)));
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            return;
        }

        var version = resultado.Version;
        var url = resultado.Url;
        if (string.IsNullOrEmpty(version) ||
            url is null ||
            !VersionPublicada.EsUrlPermitida(url))
        {
            logger?.Log("ACTUALIZACION_FALLO", "URL_RECHAZADA");
            return;
        }
        if (avisoVersionInicio.IsDisposed || columna.IsDisposed)
            return;

        urlVersionDisponible = url;
        avisoVersionInicio.AutoSize = true;
        avisoVersionInicio.Text = $"Nueva versión disponible: v{version}";
        avisoVersionInicio.Margin = new Padding(0, 0, 0, Escalar(10));
        avisoVersionInicio.Visible = true;
        columna.Recalcular();
        logger?.Log("ACTUALIZACION", "DISPONIBLE");
    }

    private void AbrirEnlaceVersion()
    {
        if (Volatile.Read(ref comprobacionVersionCancelada) != 0)
            return;

        var url = urlVersionDisponible;
        if (url is null || !VersionPublicada.EsUrlPermitida(url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            logger?.Log("ACTUALIZACION_ENLACE_FALLO", "PROCESO");
        }
    }

    private static string CodigoFalloVersion(MotivoFalloActualizacion motivo) =>
        motivo switch
        {
            MotivoFalloActualizacion.Red => "RED",
            MotivoFalloActualizacion.Timeout => "TIMEOUT",
            MotivoFalloActualizacion.Http403 => "HTTP_403",
            MotivoFalloActualizacion.Http404 => "HTTP_404",
            MotivoFalloActualizacion.Http429 => "HTTP_429",
            MotivoFalloActualizacion.HttpOtro => "HTTP_OTRO",
            MotivoFalloActualizacion.RespuestaInvalida => "RESPUESTA_INVALIDA",
            MotivoFalloActualizacion.VersionInvalida => "VERSION_INVALIDA",
            MotivoFalloActualizacion.UrlRechazada => "URL_RECHAZADA",
            _ => "ERROR"
        };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AplicarAvisoVoz();
        ActualizarCola();
        IniciarComprobacionVersion();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (avisoVozEstado is not null)
                avisoVozEstado.Cambio -= RecibirCambioAvisoVoz;
            if (Interlocked.Exchange(ref suscriptoCola, 0) == 1)
            {
                var colaActual = cola;
                if (colaActual is not null)
                    colaActual.Cambio -= RecibirCambioCola;
            }

            Interlocked.Exchange(ref comprobacionVersionCancelada, 1);
            var cts = Interlocked.Exchange(ref ctsComprobacion, null);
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
        }
        base.Dispose(disposing);
    }
}
