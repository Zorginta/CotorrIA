using System.Drawing.Drawing2D;

namespace TwitchTtsGui.VentanaNueva;

// Pinta las flechas de arriba/abajo de los campos numéricos con los colores del tema.
internal static class TemaNumeros
{
    public static void Aplicar(NumericUpDown campo)
    {
        ArgumentNullException.ThrowIfNull(campo);

        foreach (Control hijo in campo.Controls)
        {
            if (hijo is BotoneraNumero)
                return;
        }

        var botonesSistema = BuscarBotones(campo);
        if (botonesSistema is null)
            return;

        var botonera = new BotoneraNumero(campo, botonesSistema);
        campo.Controls.Add(botonera);
        botonera.Reposicionar();
        botonera.BringToFront();
    }

    private static Control? BuscarBotones(NumericUpDown campo)
    {
        foreach (Control hijo in campo.Controls)
        {
            if (hijo is not TextBox)
                return hijo;
        }

        return null;
    }

    private sealed class BotoneraNumero : Control
    {
        private readonly NumericUpDown padre;
        private readonly Control botonesSistema;
        private readonly System.Windows.Forms.Timer repeticion = new();
        private int zonaHover = -1;
        private int zonaPresionada = -1;
        private bool apretado;
        private bool reposicionando;
        private bool liberado;

        public BotoneraNumero(NumericUpDown padre, Control botonesSistema)
        {
            this.padre = padre;
            this.botonesSistema = botonesSistema;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Opaque,
                true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Name = "botoneraNumero";

            repeticion.Tick += OnRepeticionTick;

            padre.Layout += OnLayoutPadre;
            padre.Resize += OnEventoPadre;
            padre.HandleCreated += OnEventoPadre;
            padre.EnabledChanged += OnEnabledCambiado;
            padre.ForeColorChanged += OnColorCambiada;
            padre.BackColorChanged += OnColorCambiada;
            padre.FontChanged += OnEventoPadre;
            botonesSistema.LocationChanged += OnEventoPadre;
            botonesSistema.SizeChanged += OnEventoPadre;
            botonesSistema.VisibleChanged += OnEventoPadre;
            botonesSistema.HandleCreated += OnEventoPadre;
        }

        public void Reposicionar()
        {
            if (liberado || padre.IsDisposed || IsDisposed || reposicionando)
                return;

            reposicionando = true;
            try
            {
                Bounds = botonesSistema.Bounds;
                if (Parent == padre && padre.Controls.GetChildIndex(this) != 0)
                    BringToFront();
            }
            finally
            {
                reposicionando = false;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Reposicionar();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled)
                CancelarPresion();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var ancho = ClientSize.Width;
            var alto = ClientSize.Height;
            if (ancho <= 0 || alto <= 0)
                return;

            var g = e.Graphics;
            var habilitado = padre.Enabled && Enabled && !padre.ReadOnly;
            var borde = UiColors.Border;
            var mitad = alto / 2;
            var zonaHoverActiva = habilitado ? zonaHover : -1;
            var zonaPresionadaActiva = habilitado ? zonaPresionada : -1;

            using (var fondo = new SolidBrush(padre.BackColor))
                g.FillRectangle(fondo, 0, 0, ancho, alto);

            if (zonaPresionadaActiva >= 0)
            {
                using var resaltado = new SolidBrush(UiColors.Accent);
                RellenarZona(g, resaltado, zonaPresionadaActiva, mitad, ancho, alto);
            }
            else if (zonaHoverActiva >= 0)
            {
                using var resaltado = new SolidBrush(UiColors.SelectedNavigation);
                RellenarZona(g, resaltado, zonaHoverActiva, mitad, ancho, alto);
            }

            using (var linea = new Pen(borde))
            {
                g.DrawLine(linea, 0, 0, 0, alto - 1);
                g.DrawLine(linea, 0, mitad, ancho, mitad);
            }

            var anterior = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                var anchoFlecha = Math.Max(4f, ancho * 0.42f);
                var altoFlecha = Math.Max(3f, mitad * 0.42f);
                var centroX = (ancho + 1) / 2f;
                DibujarFlecha(
                    g,
                    centroX,
                    mitad / 2f + 0.5f,
                    anchoFlecha,
                    altoFlecha,
                    arriba: true,
                    ColorFlecha(0, habilitado, zonaHoverActiva, zonaPresionadaActiva));
                DibujarFlecha(
                    g,
                    centroX,
                    mitad + (alto - mitad) / 2f,
                    anchoFlecha,
                    altoFlecha,
                    arriba: false,
                    ColorFlecha(1, habilitado, zonaHoverActiva, zonaPresionadaActiva));
            }
            finally
            {
                g.SmoothingMode = anterior;
            }
        }

        private Color ColorFlecha(int zona, bool habilitado, int hover, int presionada)
        {
            if (!habilitado)
                return UiColors.Muted;
            if (zona == presionada)
                return UiColors.PrimaryText;
            if (zona == hover)
                return UiColors.Accent;
            return padre.ForeColor;
        }

        private static void RellenarZona(
            Graphics g,
            Brush brush,
            int zona,
            int mitad,
            int ancho,
            int alto)
        {
            var y = zona == 0 ? 0 : mitad;
            var altoZona = zona == 0 ? mitad : alto - mitad;
            g.FillRectangle(brush, 0, y, ancho, altoZona);
        }

        private static void DibujarFlecha(
            Graphics g,
            float centroX,
            float centroY,
            float ancho,
            float alto,
            bool arriba,
            Color color)
        {
            var mitadAncho = ancho / 2f;
            var mitadAlto = alto / 2f;
            PointF[] puntos = arriba
                ? new[]
                {
                    new PointF(centroX, centroY - mitadAlto),
                    new PointF(centroX - mitadAncho, centroY + mitadAlto),
                    new PointF(centroX + mitadAncho, centroY + mitadAlto)
                }
                : new[]
                {
                    new PointF(centroX, centroY + mitadAlto),
                    new PointF(centroX - mitadAncho, centroY - mitadAlto),
                    new PointF(centroX + mitadAncho, centroY - mitadAlto)
                };

            using var pincel = new SolidBrush(color);
            g.FillPolygon(pincel, puntos);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !padre.Enabled || !Enabled || padre.ReadOnly)
                return;

            EnfocarEntrada();
            var zona = ZonaEn(e.Y);
            if (zona < 0)
                return;

            apretado = true;
            zonaPresionada = zona;
            zonaHover = zona;
            Capture = true;

            repeticion.Stop();
            repeticion.Interval = 450;
            Ejecutar(zona);
            repeticion.Start();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var zona = ZonaEn(e.Y);
            if (zona != zonaHover)
            {
                zonaHover = zona;
                Invalidate();
            }

            if (!apretado)
                return;

            if ((Control.MouseButtons & MouseButtons.Left) == 0)
            {
                CancelarPresion();
                return;
            }

            if (zona < 0)
            {
                if (zonaPresionada >= 0)
                {
                    zonaPresionada = -1;
                    repeticion.Stop();
                    Invalidate();
                }
                return;
            }

            if (zona != zonaPresionada)
            {
                zonaPresionada = zona;
                repeticion.Stop();
                repeticion.Interval = 450;
                Ejecutar(zona);
                repeticion.Start();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
                CancelarPresion();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && apretado)
                CancelarPresion();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!apretado && zonaHover >= 0)
            {
                zonaHover = -1;
                Invalidate();
            }
        }

        private int ZonaEn(int y)
        {
            if (y < 0 || y >= ClientSize.Height)
                return -1;
            return y < ClientSize.Height / 2 ? 0 : 1;
        }

        private void EnfocarEntrada()
        {
            foreach (Control hijo in padre.Controls)
            {
                if (hijo is TextBox entrada)
                {
                    entrada.Focus();
                    return;
                }
            }
        }

        private void Ejecutar(int zona)
        {
            if (!padre.Enabled || padre.IsDisposed || padre.ReadOnly)
                return;

            if (zona == 0)
                padre.UpButton();
            else
                padre.DownButton();
        }

        private void OnRepeticionTick(object? sender, EventArgs e)
        {
            if (zonaPresionada < 0 || !padre.Enabled || !Enabled || padre.ReadOnly)
            {
                CancelarPresion();
                return;
            }

            repeticion.Interval = 55;
            Ejecutar(zonaPresionada);
        }

        private void CancelarPresion()
        {
            apretado = false;
            zonaPresionada = -1;
            repeticion.Stop();
            if (Capture)
                Capture = false;
            Invalidate();
        }

        private void OnLayoutPadre(object? sender, LayoutEventArgs e) => Reposicionar();

        private void OnEventoPadre(object? sender, EventArgs e) => Reposicionar();

        private void OnEnabledCambiado(object? sender, EventArgs e)
        {
            if (!padre.Enabled)
                CancelarPresion();
            Invalidate();
        }

        private void OnColorCambiada(object? sender, EventArgs e) => Invalidate();

        protected override void Dispose(bool disposing)
        {
            if (!liberado)
            {
                liberado = true;
                if (disposing)
                {
                    repeticion.Stop();
                    repeticion.Tick -= OnRepeticionTick;
                    repeticion.Dispose();

                    padre.Layout -= OnLayoutPadre;
                    padre.Resize -= OnEventoPadre;
                    padre.HandleCreated -= OnEventoPadre;
                    padre.EnabledChanged -= OnEnabledCambiado;
                    padre.ForeColorChanged -= OnColorCambiada;
                    padre.BackColorChanged -= OnColorCambiada;
                    padre.FontChanged -= OnEventoPadre;
                    botonesSistema.LocationChanged -= OnEventoPadre;
                    botonesSistema.SizeChanged -= OnEventoPadre;
                    botonesSistema.VisibleChanged -= OnEventoPadre;
                    botonesSistema.HandleCreated -= OnEventoPadre;
                }
            }

            base.Dispose(disposing);
        }
    }
}
