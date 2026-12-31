using System.Drawing;
using System.Windows.Forms;

namespace TwitchTtsGui.VentanaNueva;

// Columna de ajustes plana: todos los controles son hijos directos del panel.
// No usa TableLayoutPanel anidados ni modifica MaximumSize durante el layout.
// El alto se recalcula una sola vez por ancho disponible.
internal class ColumnaAjustes : Panel
{
    private enum TipoElemento
    {
        Suelto,
        Fila,
        FilaAncha,
        Bloque,
        Modelo
    }

    private sealed class Elemento
    {
        public TipoElemento Tipo;
        public Control Principal = null!;
        public Label? Etiqueta;
        public Control? Control;
        public Control? Accion;
        public Control? Opcion;
        public Padding Margen;
        public int AnchoColumnaLogico;
        public int SeparacionLogico;
        public int AnchoControlFijo;
        public bool ControlDerecha;
        public bool Rellenar;
        public bool AutoSizeOriginal;
    }

    private readonly List<Elemento> elementos = new();
    private int ultimoAnchoDisponible = -1;
    private bool construida;
    private bool aplicando;

    public ColumnaAjustes()
    {
        Margin = Padding.Empty;
        AutoScroll = false;
        DoubleBuffered = true;
    }

    protected virtual int EscalarLogico(int pixelesLogicos) =>
        LogicalToDeviceUnits(pixelesLogicos);

    private int Escalar(int pixelesLogicos) => EscalarLogico(pixelesLogicos);

    public void AgregarSuelto(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);

        var margen = control.Margin;
        var autoSizeOriginal = control.AutoSize;
        var rellenar = !autoSizeOriginal &&
            (control.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) ==
            (AnchorStyles.Left | AnchorStyles.Right);

        PrepararControlSuelto(control);

        elementos.Add(new Elemento
        {
            Tipo = TipoElemento.Suelto,
            Principal = control,
            Margen = margen,
            Rellenar = rellenar,
            AutoSizeOriginal = autoSizeOriginal
        });
        Controls.Add(control);
    }

    public void AgregarFila(
        Label etiqueta,
        Control control,
        int anchoColumnaLogico = 300,
        int separacionLogico = 12,
        int margenInferiorLogico = 6)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentNullException.ThrowIfNull(control);

        var original = control.Anchor & (AnchorStyles.Left | AnchorStyles.Right);
        var controlDerecha = original == AnchorStyles.Right;
        var anchoFijo = control.Width;
        PrepararEtiqueta(etiqueta);
        PrepararControlHijo(control);

        elementos.Add(new Elemento
        {
            Tipo = TipoElemento.Fila,
            Principal = control,
            Etiqueta = etiqueta,
            Control = control,
            Margen = new Padding(0, 0, 0, Escalar(margenInferiorLogico)),
            AnchoColumnaLogico = anchoColumnaLogico,
            SeparacionLogico = separacionLogico,
            AnchoControlFijo = anchoFijo,
            ControlDerecha = controlDerecha
        });
        Controls.Add(etiqueta);
        Controls.Add(control);
    }

    public void AgregarFilaAncha(
        Label etiqueta,
        Control control,
        int separacionLogico = 12,
        int margenInferiorLogico = 6)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentNullException.ThrowIfNull(control);

        PrepararEtiqueta(etiqueta);
        PrepararControlHijo(control);

        elementos.Add(new Elemento
        {
            Tipo = TipoElemento.FilaAncha,
            Principal = control,
            Etiqueta = etiqueta,
            Control = control,
            Margen = new Padding(0, 0, 0, Escalar(margenInferiorLogico)),
            SeparacionLogico = separacionLogico
        });
        Controls.Add(etiqueta);
        Controls.Add(control);
    }

    public void AgregarBloque(
        Label etiqueta,
        Control control,
        int separacionLogico = 4,
        int margenInferiorLogico = 6)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentNullException.ThrowIfNull(control);

        PrepararEtiqueta(etiqueta);
        PrepararControlHijo(control);

        elementos.Add(new Elemento
        {
            Tipo = TipoElemento.Bloque,
            Principal = control,
            Etiqueta = etiqueta,
            Control = control,
            Margen = new Padding(0, 0, 0, Escalar(margenInferiorLogico)),
            SeparacionLogico = separacionLogico
        });
        Controls.Add(etiqueta);
        Controls.Add(control);
    }

    public void AgregarFilaModelo(
        Label etiqueta,
        Control modelo,
        Control accion,
        Control opcion,
        int separacionLogico = 12,
        int margenInferiorLogico = 6)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentNullException.ThrowIfNull(modelo);
        ArgumentNullException.ThrowIfNull(accion);
        ArgumentNullException.ThrowIfNull(opcion);

        PrepararEtiqueta(etiqueta);
        PrepararControlHijo(modelo);
        PrepararControlHijo(accion);
        PrepararControlHijo(opcion);

        elementos.Add(new Elemento
        {
            Tipo = TipoElemento.Modelo,
            Principal = modelo,
            Etiqueta = etiqueta,
            Control = modelo,
            Accion = accion,
            Opcion = opcion,
            Margen = new Padding(0, 0, 0, Escalar(margenInferiorLogico)),
            SeparacionLogico = separacionLogico
        });
        Controls.Add(etiqueta);
        Controls.Add(modelo);
        Controls.Add(accion);
        Controls.Add(opcion);
    }

    public void FinalizarConstruccion()
    {
        construida = true;
        ultimoAnchoDisponible = -1;
        AplicarLayout();
    }

    public void Recalcular()
    {
        ultimoAnchoDisponible = -1;
        AplicarLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!construida || aplicando)
            return;
        AplicarLayout();
    }

    private void AplicarLayout()
    {
        if (!construida || aplicando || IsDisposed || Width <= 0)
            return;

        var disponible = DisplayRectangle;
        if (disponible.Width <= 0)
            return;
        if (disponible.Width == ultimoAnchoDisponible)
            return;

        aplicando = true;
        SuspendLayout();
        try
        {
            ultimoAnchoDisponible = disponible.Width;
            var x = disponible.Left;
            var y = disponible.Top;
            var ancho = disponible.Width;

            foreach (var elemento in elementos)
            {
                y += elemento.Margen.Top;
                var anchoElemento = Math.Max(1, ancho - elemento.Margen.Horizontal);
                var izquierda = x + elemento.Margen.Left;
                int alto;

                switch (elemento.Tipo)
                {
                    case TipoElemento.Suelto:
                        alto = AcomodarSuelto(elemento, izquierda, y, anchoElemento);
                        break;
                    case TipoElemento.Fila:
                        alto = AcomodarFila(elemento, izquierda, y, anchoElemento);
                        break;
                    case TipoElemento.FilaAncha:
                        alto = AcomodarFilaAncha(elemento, izquierda, y, anchoElemento);
                        break;
                    case TipoElemento.Bloque:
                        alto = AcomodarBloque(elemento, izquierda, y, anchoElemento);
                        break;
                    case TipoElemento.Modelo:
                        alto = AcomodarModelo(elemento, izquierda, y, anchoElemento);
                        break;
                    default:
                        alto = 0;
                        break;
                }

                y += alto + elemento.Margen.Bottom;
            }

            var altoTotal = y + Padding.Bottom;
            if (Height != altoTotal)
                Height = altoTotal;
        }
        finally
        {
            ResumeLayout(false);
            aplicando = false;
        }
    }

    private int AcomodarSuelto(Elemento elemento, int izquierda, int top, int ancho)
    {
        var control = elemento.Principal;
        int w;
        int h;

        if (elemento.Rellenar)
        {
            w = ancho;
            h = Math.Max(1, control.Height);
        }
        else if (control is Label or LinkLabel)
        {
            if (elemento.AutoSizeOriginal)
            {
                var medida = MedirTexto(control.Text, control.Font, ancho);
                w = medida.Width;
                h = medida.Height;
            }
            else
            {
                w = Math.Min(ancho, Math.Max(1, control.Width));
                h = Math.Max(1, control.Height);
            }
        }
        else if (control is CheckBox check)
        {
            var medida = MedirCheck(check, ancho);
            w = medida.Width;
            h = medida.Height;
        }
        else if (control is Button boton)
        {
            var medida = MedirBoton(boton, ancho);
            w = medida.Width;
            h = medida.Height;
        }
        else
        {
            w = Math.Min(ancho, Math.Max(1, control.Width));
            h = Math.Max(1, control.Height);
        }

        control.SetBounds(izquierda, top, w, h);
        return h;
    }

    private int AcomodarFila(Elemento elemento, int izquierda, int top, int ancho)
    {
        var etiqueta = elemento.Etiqueta!;
        var control = elemento.Control!;
        var anchoColumna = Escalar(elemento.AnchoColumnaLogico);
        var separacion = Escalar(elemento.SeparacionLogico);
        var anchoEtiquetaMax = Math.Max(1, ancho - anchoColumna - separacion);
        var medidaEtiqueta = MedirTexto(etiqueta.Text, etiqueta.Font, anchoEtiquetaMax);
        var anchoControl = elemento.ControlDerecha ? elemento.AnchoControlFijo : anchoColumna;
        anchoControl = Math.Min(ancho, Math.Max(1, anchoControl));
        var altoControl = AltoControl(control, anchoControl);
        var altoFila = Math.Max(medidaEtiqueta.Height, altoControl);

        etiqueta.SetBounds(
            izquierda,
            top + (altoFila - medidaEtiqueta.Height) / 2,
            medidaEtiqueta.Width,
            medidaEtiqueta.Height);
        control.SetBounds(
            izquierda + ancho - anchoControl,
            top + (altoFila - altoControl) / 2,
            anchoControl,
            altoControl);
        return altoFila;
    }

    private int AcomodarFilaAncha(Elemento elemento, int izquierda, int top, int ancho)
    {
        var etiqueta = elemento.Etiqueta!;
        var control = elemento.Control!;
        var separacion = Escalar(elemento.SeparacionLogico);
        var medidaEtiqueta = MedirTexto(etiqueta.Text, etiqueta.Font, ancho);
        var anchoControl = Math.Max(1, ancho - medidaEtiqueta.Width - separacion);
        var altoControl = AltoControl(control, anchoControl);
        var altoFila = Math.Max(medidaEtiqueta.Height, altoControl);

        etiqueta.SetBounds(
            izquierda,
            top + (altoFila - medidaEtiqueta.Height) / 2,
            medidaEtiqueta.Width,
            medidaEtiqueta.Height);
        control.SetBounds(
            izquierda + medidaEtiqueta.Width + separacion,
            top + (altoFila - altoControl) / 2,
            anchoControl,
            altoControl);
        return altoFila;
    }

    private int AcomodarBloque(Elemento elemento, int izquierda, int top, int ancho)
    {
        var etiqueta = elemento.Etiqueta!;
        var control = elemento.Control!;
        var separacion = Escalar(elemento.SeparacionLogico);
        var medidaEtiqueta = MedirTexto(etiqueta.Text, etiqueta.Font, ancho);
        var altoControl = AltoControl(control, ancho);

        etiqueta.SetBounds(izquierda, top, medidaEtiqueta.Width, medidaEtiqueta.Height);
        control.SetBounds(
            izquierda,
            top + medidaEtiqueta.Height + separacion,
            ancho,
            altoControl);
        return medidaEtiqueta.Height + separacion + altoControl;
    }

    private int AcomodarModelo(Elemento elemento, int izquierda, int top, int ancho)
    {
        var etiqueta = elemento.Etiqueta!;
        var modelo = elemento.Control!;
        var accion = elemento.Accion!;
        var opcion = elemento.Opcion!;
        var separacion = Escalar(elemento.SeparacionLogico);
        var separacionLineas = Escalar(6);
        var separacionAcciones = Escalar(12);

        var medidaEtiqueta = MedirTexto(etiqueta.Text, etiqueta.Font, ancho);
        var anchoCompuesto = Math.Max(1, ancho - medidaEtiqueta.Width - separacion);
        var altoModelo = AltoControl(modelo, anchoCompuesto);
        var medidaAccion = MedirBoton((Button)accion, anchoCompuesto);
        var anchoOpcion = Math.Max(1, anchoCompuesto - medidaAccion.Width - separacionAcciones);
        var medidaOpcion = MedirCheck((CheckBox)opcion, anchoOpcion);
        var altoAcciones = Math.Max(medidaAccion.Height, medidaOpcion.Height);
        var altoCompuesto = altoModelo + separacionLineas + altoAcciones;
        var altoFila = Math.Max(medidaEtiqueta.Height, altoCompuesto);

        var xCompuesto = izquierda + medidaEtiqueta.Width + separacion;
        etiqueta.SetBounds(
            izquierda,
            top + (altoFila - medidaEtiqueta.Height) / 2,
            medidaEtiqueta.Width,
            medidaEtiqueta.Height);
        modelo.SetBounds(xCompuesto, top, anchoCompuesto, altoModelo);

        var yAcciones = top + altoModelo + separacionLineas;
        accion.SetBounds(
            xCompuesto,
            yAcciones + (altoAcciones - medidaAccion.Height) / 2,
            medidaAccion.Width,
            medidaAccion.Height);
        opcion.SetBounds(
            xCompuesto + medidaAccion.Width + separacionAcciones,
            yAcciones + (altoAcciones - medidaOpcion.Height) / 2,
            medidaOpcion.Width,
            medidaOpcion.Height);
        return altoFila;
    }

    private int AltoControl(Control control, int ancho)
    {
        if (control is Button boton)
            return MedirBoton(boton, ancho).Height;
        if (control is CheckBox check)
            return MedirCheck(check, ancho).Height;
        return Math.Max(1, control.Height);
    }

    private Size MedirBoton(Button boton, int anchoMaximo)
    {
        var preferido = boton.GetPreferredSize(Size.Empty);
        var ancho = Math.Min(anchoMaximo, Math.Max(preferido.Width, boton.MinimumSize.Width));
        var alto = Math.Max(preferido.Height, boton.MinimumSize.Height);
        return new Size(Math.Max(1, ancho), Math.Max(1, alto));
    }

    private Size MedirCheck(CheckBox check, int anchoMaximo)
    {
        var preferido = check.GetPreferredSize(Size.Empty);
        var ancho = Math.Min(Math.Max(1, anchoMaximo), Math.Max(1, preferido.Width));
        if (ancho >= preferido.Width)
            return new Size(ancho, Math.Max(1, preferido.Height));

        var glifo = Escalar(13);
        var separacion = Escalar(4);
        var anchoTexto = Math.Max(1, ancho - glifo - separacion);
        var texto = MedirTextoEnvuelto(check.Text, check.Font, anchoTexto);
        var alto = Math.Max(texto.Height, glifo) + Escalar(2);
        return new Size(ancho, Math.Max(1, alto));
    }

    private Size MedirTexto(string texto, Font fuente, int anchoMaximo)
    {
        var natural = MedirTextoSinCorte(texto, fuente);
        var ancho = Math.Min(Math.Max(1, anchoMaximo), Math.Max(1, natural.Width));
        var envuelto = MedirTextoEnvuelto(texto, fuente, ancho);
        var alto = Math.Max(envuelto.Height, fuente.Height) + Escalar(2);
        return new Size(ancho, Math.Max(1, alto));
    }

    private static Size MedirTextoSinCorte(string? texto, Font fuente)
    {
        if (string.IsNullOrEmpty(texto))
            return new Size(0, fuente.Height);
        return TextRenderer.MeasureText(
            texto,
            fuente,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.SingleLine | TextFormatFlags.WordBreak);
    }

    private static Size MedirTextoEnvuelto(string? texto, Font fuente, int ancho)
    {
        if (string.IsNullOrEmpty(texto))
            return new Size(Math.Max(1, ancho), fuente.Height);
        return TextRenderer.MeasureText(
            texto,
            fuente,
            new Size(Math.Max(1, ancho), int.MaxValue),
            TextFormatFlags.WordBreak);
    }

    private static void PrepararEtiqueta(Label etiqueta)
    {
        etiqueta.AutoSize = false;
        etiqueta.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        etiqueta.Dock = DockStyle.None;
        etiqueta.Margin = Padding.Empty;
    }

    private static void PrepararControlHijo(Control control)
    {
        if (control is Label or LinkLabel or CheckBox or Button)
            control.AutoSize = false;
        control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        control.Dock = DockStyle.None;
        control.Margin = Padding.Empty;
    }

    private static void PrepararControlSuelto(Control control)
    {
        if (control is Label or LinkLabel or CheckBox or Button)
            control.AutoSize = false;
        if (control.Dock != DockStyle.None)
            control.Dock = DockStyle.None;
        control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
    }
}
