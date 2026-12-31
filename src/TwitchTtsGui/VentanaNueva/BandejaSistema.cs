using TwitchTtsApp.Logging;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class BandejaSistema : IDisposable
{
    private readonly AppLogger? logger;
    private readonly ContextMenuStrip menu;
    private readonly NotifyIcon notify;
    private bool dispuesto;

    public BandejaSistema(
        Icon icono,
        string version,
        Action mostrar,
        Action cerrar,
        AppLogger? logger)
    {
        this.logger = logger;
        menu = new ContextMenuStrip();

        try
        {
            InicioConWindows.MigrarValorAnterior();
        }
        catch (Exception ex)
        {
            this.logger?.Log("BANDEJA_INICIO_MIGRACION_FALLO", ex.GetType().Name);
        }

        menu.Items.Add(new ToolStripMenuItem($"CotorrIA v{version}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());

        var inicioItem = new ToolStripMenuItem("Iniciar con Windows") { CheckOnClick = true };
        try
        {
            inicioItem.Checked = InicioConWindows.EstaActivado();
        }
        catch (Exception ex)
        {
            inicioItem.Checked = false;
            this.logger?.Log("BANDEJA_INICIO_LEER_FALLO", ex.GetType().Name);
        }
        inicioItem.Click += (_, _) =>
        {
            var solicitado = inicioItem.Checked;
            try
            {
                InicioConWindows.Cambiar(solicitado);
            }
            catch (Exception ex)
            {
                inicioItem.Checked = !solicitado;
                this.logger?.Log("BANDEJA_INICIO_FALLO", ex.GetType().Name);
                MessageBox.Show(
                    "No se pudo cambiar el inicio con Windows.",
                    "Inicio con Windows",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        };
        menu.Items.Add(inicioItem);

        var abrirItem = new ToolStripMenuItem("Abrir");
        abrirItem.Click += (_, _) => EjecutarAccion(mostrar);
        menu.Items.Add(abrirItem);

        var cerrarItem = new ToolStripMenuItem("Cerrar");
        cerrarItem.Click += (_, _) => EjecutarAccion(cerrar);
        menu.Items.Add(cerrarItem);

        notify = new NotifyIcon
        {
            Text = $"CotorrIA v{version}",
            Visible = true,
            Icon = icono,
            ContextMenuStrip = menu
        };
        notify.DoubleClick += (_, _) => EjecutarAccion(mostrar);
    }

    public bool Visible => !dispuesto && notify.Visible;

    public void Ocultar()
    {
        if (dispuesto)
            return;
        try
        {
            notify.Visible = false;
        }
        catch (Exception ex)
        {
            logger?.Log("BANDEJA_OCULTAR_FALLO", ex.GetType().Name);
        }
    }

    public void Dispose()
    {
        if (dispuesto)
            return;
        dispuesto = true;

        try
        {
            notify.Visible = false;
        }
        catch (Exception ex)
        {
            logger?.Log("BANDEJA_OCULTAR_FALLO", ex.GetType().Name);
        }
        try
        {
            notify.Icon = null;
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
        try
        {
            notify.ContextMenuStrip = null;
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
        try
        {
            notify.Dispose();
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
        try
        {
            menu.Dispose();
        }
        catch (Exception ex)
        {
            logger?.Log("CIERRE_UI_FALLO", ex.GetType().Name);
        }
    }

    private void EjecutarAccion(Action accion)
    {
        try
        {
            accion();
        }
        catch (Exception ex)
        {
            logger?.Log("BANDEJA_ACCION_FALLO", ex.GetType().Name);
        }
    }
}
