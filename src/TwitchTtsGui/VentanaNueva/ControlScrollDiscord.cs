using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TwitchTtsGui.VentanaNueva;

// Contenedor de una sola area desplazable con barra propia.
// No usa AutoScroll nativo; el contenido conserva su Height natural y el host
// solo mueve su Location. Integra ColumnaAjustes sin TableLayoutPanel extra.
internal sealed class ControlScrollDiscord : Panel
{
    private const int AnchoZonaLogico = 12;
    private const int LineaRuedaLogica = 20;

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    private readonly BarraScrollDiscord barra;
    private readonly HashSet<Control> controlesEnganchados = new();
    private Control? contenido;
    private Form? formularioObservado;
    private int offset;
    private int maxOffset;
    private int altoVisible;
    private int altoContenido;
    private int restoRueda;
    private int actualizando;
    private bool recalcularPendiente;
    private bool hayBarra;
    private bool registrado;
    private Control? ultimoEnfocado;

    public ControlScrollDiscord()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        AutoScroll = false;
        TabStop = false;

        barra = new BarraScrollDiscord(this)
        {
            TabStop = false,
            Visible = false
        };
        Controls.Add(barra);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? Contenido
    {
        get => contenido;
        set
        {
            if (ReferenceEquals(contenido, value))
                return;

            if (contenido is not null)
            {
                contenido.SizeChanged -= ContenidoSizeChanged;
                DesengancharControles();
                if (contenido.Parent == this)
                    Controls.Remove(contenido);
            }

            contenido = value;
            offset = 0;
            restoRueda = 0;
            ultimoEnfocado = null;

            if (contenido is not null)
            {
                contenido.Dock = DockStyle.None;
                contenido.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                Controls.Add(contenido);
                barra.BringToFront();
                contenido.SizeChanged += ContenidoSizeChanged;
                EngancharControles(contenido);
            }

            RecalcularLayout();
        }
    }

    internal int DesplazamientoActual => offset;
    internal int MaximoDesplazamientoActual => maxOffset;
    internal bool BarraVisibleActual => hayBarra;
    internal Rectangle PulgarActual => barra.RectanguloPulgar;
    internal bool ArrastrandoActual => barra.Arrastrando;
    internal bool HoverActual => barra.Hover;
    internal Color ColorPulgarActual => barra.ColorPulgarActual;

    internal int Escalar(int pixelesLogicos) =>
        Math.Max(1, LogicalToDeviceUnits(pixelesLogicos));

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (barra is not null)
            barra.BackColor = BackColor;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        RecalcularLayout();
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        if (barra is not null && barra.Arrastrando)
            barra.CancelarInteraccion();
        RecalcularLayout();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
            RecalcularLayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        if (barra is not null)
            barra.BackColor = BackColor;
        RecalcularLayout();
        if (barra is not null)
            barra.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegistrarEnFiltro();
        SuscribirFormulario();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (IsHandleCreated)
            SuscribirFormulario();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        QuitarDelFiltro();
        DesuscribirFormulario();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            QuitarDelFiltro();
            DesuscribirFormulario();
            if (contenido is not null)
                contenido.SizeChanged -= ContenidoSizeChanged;
            DesengancharControles();
        }
        base.Dispose(disposing);
    }

    private void RegistrarEnFiltro()
    {
        if (registrado)
            return;
        registrado = true;
        FiltroRuedaScrollDiscord.Registrar(this);
    }

    private void QuitarDelFiltro()
    {
        if (!registrado)
            return;
        registrado = false;
        FiltroRuedaScrollDiscord.Quitar(this);
    }

    private void SuscribirFormulario()
    {
        var formulario = FindForm();
        if (formulario is null || ReferenceEquals(formulario, formularioObservado))
            return;
        DesuscribirFormulario();
        formularioObservado = formulario;
        formularioObservado.FormClosed += FormularioCerrado;
        formularioObservado.Deactivate += FormularioDesactivado;
    }

    private void DesuscribirFormulario()
    {
        if (formularioObservado is null)
            return;
        if (!formularioObservado.IsDisposed)
        {
            formularioObservado.FormClosed -= FormularioCerrado;
            formularioObservado.Deactivate -= FormularioDesactivado;
        }
        formularioObservado = null;
    }

    private void FormularioCerrado(object? sender, FormClosedEventArgs e)
    {
        if (barra is not null)
            barra.CancelarInteraccion();
        DesuscribirFormulario();
        QuitarDelFiltro();
    }

    private void FormularioDesactivado(object? sender, EventArgs e)
    {
        if (barra is not null)
            barra.CancelarInteraccion();
    }

    private void ContenidoSizeChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, contenido))
            RecalcularLayout();
    }

    private void ContenidoControlAdded(object? sender, ControlEventArgs e)
    {
        if (e.Control is not null)
            EngancharControles(e.Control);
        RecalcularLayout();
    }

    private void EngancharControles(Control raiz)
    {
        if (raiz.IsDisposed || !controlesEnganchados.Add(raiz))
            return;
        raiz.Enter += ControlEnter;
        raiz.ControlAdded += ContenidoControlAdded;
        foreach (Control hijo in raiz.Controls)
            EngancharControles(hijo);
    }

    private void DesengancharControles()
    {
        foreach (var control in controlesEnganchados)
        {
            if (control.IsDisposed)
                continue;
            control.Enter -= ControlEnter;
            control.ControlAdded -= ContenidoControlAdded;
        }
        controlesEnganchados.Clear();
    }

    private void ControlEnter(object? sender, EventArgs e)
    {
        if (sender is not Control control || control.IsDisposed)
            return;
        var objetivo = ObtenerControlConFoco(control);
        if (objetivo is null)
            return;
        ultimoEnfocado = objetivo;
        AsegurarVisible(objetivo);
    }

    private static Control? ObtenerControlConFoco(Control control)
    {
        if (control.Focused)
        {
            for (Control? actual = control; actual is not null; actual = actual.Parent)
            {
                if (actual is UpDownBase upDown)
                    return upDown;
            }
            return control;
        }

        if (control is UpDownBase arribaAbajo && arribaAbajo.ContainsFocus)
            return arribaAbajo;
        return null;
    }

    private void RecalcularLayout()
    {
        if (IsDisposed || barra is null)
            return;
        if (actualizando > 0)
        {
            recalcularPendiente = true;
            return;
        }

        actualizando++;
        try
        {
            do
            {
                recalcularPendiente = false;
                var anchoHost = ClientSize.Width;
                var altoHost = ClientSize.Height;
                var anchoZona = Escalar(AnchoZonaLogico);
                if (anchoHost > 0 && altoHost > 0)
                {
                    var boundsBarra = new Rectangle(
                        Math.Max(0, anchoHost - anchoZona), 0,
                        Math.Min(anchoZona, anchoHost), altoHost);
                    if (barra.Bounds != boundsBarra)
                        barra.Bounds = boundsBarra;
                }

                if (contenido is null || contenido.IsDisposed || anchoHost <= 0)
                {
                    offset = 0;
                    maxOffset = 0;
                    altoVisible = Math.Max(0, altoHost);
                    altoContenido = 0;
                    restoRueda = 0;
                    ActualizarBarra(false);
                    continue;
                }

                if (contenido.Width != anchoHost)
                    contenido.Width = anchoHost;

                altoVisible = Math.Max(0, altoHost);
                altoContenido = Math.Max(0, contenido.Height);
                var diferencia = altoContenido - altoVisible;
                maxOffset = diferencia > 1 ? diferencia : 0;
                if (maxOffset <= 0)
                {
                    offset = 0;
                    restoRueda = 0;
                }
                else
                {
                    offset = Math.Clamp(offset, 0, maxOffset);
                }

                var ubicacion = new Point(0, -offset);
                if (contenido.Location != ubicacion)
                    contenido.Location = ubicacion;

                var mostrar = maxOffset > 0;
                ActualizarBarra(mostrar);
                barra.Actualizar(altoVisible, altoContenido, maxOffset, offset);
            }
            while (recalcularPendiente);
        }
        finally
        {
            actualizando--;
        }
    }

    private void ActualizarBarra(bool mostrar)
    {
        if (hayBarra == mostrar)
            return;
        hayBarra = mostrar;
        barra.Visible = mostrar;
        if (!mostrar)
            barra.CancelarInteraccion();
    }

    internal bool AplicarOffset(int nuevo)
    {
        nuevo = Math.Clamp(nuevo, 0, Math.Max(0, maxOffset));
        if (nuevo == offset)
            return false;
        offset = nuevo;
        if (contenido is not null && !contenido.IsDisposed)
        {
            var ubicacion = new Point(0, -offset);
            if (contenido.Location != ubicacion)
                contenido.Location = ubicacion;
        }
        barra.Actualizar(altoVisible, altoContenido, maxOffset, offset);
        return true;
    }

    internal bool DesplazarPorRueda(int delta)
    {
        if (maxOffset <= 0 || delta == 0)
            return false;

        restoRueda += delta;
        var pasos = restoRueda / 120;
        restoRueda %= 120;
        if (pasos == 0)
            return false;

        var lineas = SystemInformation.MouseWheelScrollLines;
        var desplazamiento = lineas <= 0
            ? Math.Sign(pasos) * Math.Max(1, altoVisible)
            : pasos * lineas * Escalar(LineaRuedaLogica);
        return AplicarOffset(offset - desplazamiento);
    }

    internal void AsegurarVisible(Control control)
    {
        if (contenido is null || control.IsDisposed || maxOffset <= 0 || altoVisible <= 0)
            return;
        if (!EsParteDelContenido(control))
            return;

        Rectangle rect;
        if (control.Parent is not null)
        {
            var pantalla = control.Parent.RectangleToScreen(control.Bounds);
            rect = contenido.RectangleToClient(pantalla);
        }
        else
        {
            rect = control.Bounds;
        }

        var nuevo = offset;
        if (rect.Top < offset)
            nuevo = rect.Top;
        else if (rect.Bottom > offset + altoVisible)
            nuevo = rect.Bottom - altoVisible;
        AplicarOffset(nuevo);
    }

    private bool EsParteDelContenido(Control control)
    {
        for (Control? actual = control; actual is not null; actual = actual.Parent)
        {
            if (ReferenceEquals(actual, contenido))
                return true;
        }
        return false;
    }

    internal bool ManejarTeclaNavegacion(Keys keyData, Control? enfocado)
    {
        if (maxOffset <= 0 || altoVisible <= 0)
            return false;
        if (enfocado is TextBoxBase or UpDownBase or ComboBox or ListControl)
            return false;

        var tecla = (int)(keyData & Keys.KeyCode);
        var modificadores = (int)(keyData & (Keys.Control | Keys.Alt | Keys.Shift));
        if (tecla == (int)Keys.PageUp)
        {
            if (modificadores != 0)
                return false;
            AplicarOffset(offset - altoVisible);
            return true;
        }
        if (tecla == (int)Keys.PageDown)
        {
            if (modificadores != 0)
                return false;
            AplicarOffset(offset + altoVisible);
            return true;
        }
        if (tecla == (int)Keys.Home)
        {
            if ((modificadores & ~(int)Keys.Control) != 0)
                return false;
            AplicarOffset(0);
            return true;
        }
        if (tecla == (int)Keys.End)
        {
            if ((modificadores & ~(int)Keys.Control) != 0)
                return false;
            AplicarOffset(maxOffset);
            return true;
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ContainsFocus)
        {
            var enfocado = ObtenerControlEnfocado() ?? ultimoEnfocado;
            if (ManejarTeclaNavegacion(keyData, enfocado))
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static Control? ObtenerControlEnfocado()
    {
        try
        {
            var hwnd = GetFocus();
            return hwnd == IntPtr.Zero ? null : Control.FromHandle(hwnd);
        }
        catch
        {
            return null;
        }
    }

    internal bool ContieneControl(Control control)
    {
        for (Control? actual = control; actual is not null; actual = actual.Parent)
        {
            if (ReferenceEquals(actual, this))
                return true;
        }
        return false;
    }

    internal bool TieneDesplegableAbierto()
    {
        if (contenido is null || contenido.IsDisposed)
            return false;
        var pendientes = new Stack<Control>();
        pendientes.Push(contenido);
        while (pendientes.Count > 0)
        {
            var actual = pendientes.Pop();
            if (actual.IsDisposed)
                continue;
            if (actual is ComboBox { DroppedDown: true })
                return true;
            foreach (Control hijo in actual.Controls)
                pendientes.Push(hijo);
        }
        return false;
    }

    internal bool DebeCederRuedaA(Control destino)
    {
        for (Control? actual = destino; actual is not null && !ReferenceEquals(actual, this);
             actual = actual.Parent)
        {
            if (actual is TextBoxBase { Multiline: true })
                return true;
            if (actual is ListControl and not ComboBox)
                return true;
        }
        return false;
    }
}
