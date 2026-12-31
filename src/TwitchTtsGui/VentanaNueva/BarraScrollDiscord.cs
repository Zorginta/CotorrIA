using System.Drawing.Drawing2D;

namespace TwitchTtsGui.VentanaNueva;

// Barra visual del control de scroll: pulgar gris solido, redondeado y sin flechas.
// La zona de impacto ocupa todo el ancho del control; el pulgar se dibuja a la derecha.
internal sealed class BarraScrollDiscord : Control
{
    private readonly ControlScrollDiscord host;
    private int trackTop;
    private int trackHeight;
    private int thumbTop;
    private int thumbHeight;
    private int altoVisible;
    private int altoContenido;
    private int maxOffset;
    private int offset;
    private bool hover;
    private bool arrastrando;
    private int inicioY;
    private int offsetInicio;

    public BarraScrollDiscord(ControlScrollDiscord host)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        BackColor = host.BackColor;
    }

    public bool Hover => hover;
    public bool Arrastrando => arrastrando;
    public Color ColorPulgarActual =>
        hover || arrastrando ? UiColors.Text : UiColors.Muted;
    public Rectangle RectanguloPulgar => new(0, thumbTop, Width, thumbHeight);

    internal void Actualizar(int visible, int total, int maximo, int actual)
    {
        altoVisible = Math.Max(0, visible);
        altoContenido = Math.Max(1, total);
        maxOffset = Math.Max(0, maximo);
        offset = Math.Max(0, actual);
        CalcularGeometria();
        Invalidate();
    }

    internal void CancelarInteraccion()
    {
        arrastrando = false;
        hover = false;
        if (Capture)
            Capture = false;
        Invalidate();
    }

    private void CalcularGeometria()
    {
        if (Width <= 0 || Height <= 0)
        {
            trackTop = 0;
            trackHeight = 0;
            thumbTop = 0;
            thumbHeight = 0;
            return;
        }

        var margen = host.Escalar(2);
        trackTop = Math.Min(margen, Height / 2);
        trackHeight = Math.Max(1, Height - trackTop * 2);

        var minimo = Math.Min(trackHeight, Math.Max(1, host.Escalar(24)));
        var alto = altoContenido > 0
            ? (int)Math.Round(trackHeight * (double)altoVisible / altoContenido)
            : trackHeight;
        alto = Math.Clamp(alto, minimo, trackHeight);
        thumbHeight = Math.Max(1, alto);

        var recorrido = Math.Max(0, trackHeight - thumbHeight);
        var relativo = maxOffset > 0
            ? (int)Math.Round(recorrido * (offset / (double)maxOffset))
            : 0;
        relativo = Math.Clamp(relativo, 0, recorrido);
        thumbTop = trackTop + relativo;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (maxOffset <= 0 || altoContenido <= 0 || thumbHeight <= 0 || Width <= 0)
            return;

        var anchoVisual = host.Escalar(5);
        var margenDerecho = Math.Max(1, host.Escalar(2));
        var x = Width - margenDerecho - anchoVisual;
        if (x < 0)
        {
            x = 0;
            anchoVisual = Math.Max(1, Width);
        }

        var rect = new RectangleF(x, thumbTop, anchoVisual, thumbHeight);
        var radio = Math.Min(anchoVisual, thumbHeight) / 2f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var camino = CrearRectanguloRedondeado(rect, radio);
        using var pincel = new SolidBrush(ColorPulgarActual);
        e.Graphics.FillPath(pincel, camino);
    }

    private static GraphicsPath CrearRectanguloRedondeado(RectangleF r, float radio)
    {
        var camino = new GraphicsPath();
        if (radio <= 0f || r.Width <= 0f || r.Height <= 0f)
        {
            camino.AddRectangle(r);
            return camino;
        }

        var diametro = radio * 2f;
        camino.AddArc(r.X, r.Y, diametro, diametro, 180f, 90f);
        camino.AddArc(r.Right - diametro, r.Y, diametro, diametro, 270f, 90f);
        camino.AddArc(r.Right - diametro, r.Bottom - diametro, diametro, diametro, 0f, 90f);
        camino.AddArc(r.X, r.Bottom - diametro, diametro, diametro, 90f, 90f);
        camino.CloseFigure();
        return camino;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (arrastrando)
        {
            var recorrido = trackHeight - thumbHeight;
            if (recorrido > 0 && maxOffset > 0)
            {
                var delta = e.Y - inicioY;
                var nuevo = offsetInicio +
                    (int)Math.Round(delta * (double)maxOffset / recorrido);
                host.AplicarOffset(nuevo);
            }
            return;
        }

        var nuevoHover = RectanguloPulgar.Contains(e.Location);
        if (nuevoHover != hover)
        {
            hover = nuevoHover;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!arrastrando && hover)
        {
            hover = false;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || maxOffset <= 0 || thumbHeight <= 0)
            return;

        var pulgar = RectanguloPulgar;
        if (!pulgar.Contains(e.Location))
        {
            var recorrido = trackHeight - thumbHeight;
            if (recorrido <= 0)
                return;
            var topDeseado = e.Y - thumbHeight / 2;
            var relativo = Math.Clamp(topDeseado - trackTop, 0, recorrido);
            var nuevo = (int)Math.Round(relativo * (double)maxOffset / recorrido);
            host.AplicarOffset(nuevo);
        }

        inicioY = e.Y;
        offsetInicio = host.DesplazamientoActual;
        arrastrando = true;
        hover = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        TerminarArrastre(e.Location);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && arrastrando)
        {
            arrastrando = false;
            hover = false;
            Invalidate();
        }
    }

    private void TerminarArrastre(Point? punto)
    {
        var estaba = arrastrando;
        arrastrando = false;
        if (Capture)
            Capture = false;
        if (estaba || punto.HasValue)
        {
            hover = punto.HasValue && RectanguloPulgar.Contains(punto.Value);
            Invalidate();
        }
    }
}
