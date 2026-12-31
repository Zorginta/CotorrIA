using System.Runtime.InteropServices;

namespace TwitchTtsGui.VentanaNueva;

// Filtro global de rueda para los controles de scroll de la ventana principal.
// Solo actua cuando la ventana activa es VentanaPrincipalNueva; nunca en
// dialogos. Se quita cuando no quedan controles vivos.
internal sealed class FiltroRuedaScrollDiscord : IMessageFilter
{
    private const int WmMouseWheel = 0x020A;
    private const int SbVert = 1;
    private const uint SifAll = 0x17;

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint cbSize;
        public uint fMask;
        public int nMin;
        public int nMax;
        public uint nPage;
        public int nPos;
        public int nTrackPos;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point punto);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetScrollInfo(IntPtr hwnd, int nBar, ref ScrollInfo si);

    private static readonly FiltroRuedaScrollDiscord Instancia = new();
    private static readonly List<ControlScrollDiscord> hosts = new();
    private static bool instalado;

    internal static int CantidadHosts => hosts.Count;
    internal static bool Instalado => instalado;

    internal static void Registrar(ControlScrollDiscord host)
    {
        if (!hosts.Contains(host))
            hosts.Add(host);
        if (!instalado)
        {
            Application.AddMessageFilter(Instancia);
            instalado = true;
        }
    }

    internal static void Quitar(ControlScrollDiscord host)
    {
        hosts.Remove(host);
        if (hosts.Count == 0 && instalado)
        {
            Application.RemoveMessageFilter(Instancia);
            instalado = false;
        }
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WmMouseWheel)
            return false;

        var lParam = m.LParam.ToInt64();
        var punto = new Point(
            (short)(lParam & 0xFFFF),
            (short)((lParam >> 16) & 0xFFFF));
        var delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
        if (delta == 0)
            return false;

        return ProcesarRueda(punto, delta, Form.ActiveForm);
    }

    internal static bool ProcesarRueda(Point puntoPantalla, int delta, Form? formularioActivo)
    {
        if (delta == 0)
            return false;
        if (formularioActivo is not VentanaPrincipalNueva ||
            !formularioActivo.Visible ||
            !formularioActivo.Enabled)
        {
            return false;
        }

        ControlScrollDiscord? host = null;
        for (var i = hosts.Count - 1; i >= 0; i--)
        {
            var candidato = hosts[i];
            if (candidato.IsDisposed || !candidato.Enabled || !candidato.Visible ||
                !candidato.IsHandleCreated)
            {
                continue;
            }
            if (!ReferenceEquals(candidato.FindForm(), formularioActivo))
                continue;
            var pantalla = candidato.RectangleToScreen(candidato.ClientRectangle);
            if (!pantalla.Contains(puntoPantalla))
                continue;
            host = candidato;
            break;
        }

        if (host is null)
            return false;
        if (host.TieneDesplegableAbierto())
            return false;

        var destino = ObtenerControlEnPunto(puntoPantalla);
        return ProcesarRuedaEnHost(host, destino, delta);
    }

    internal static bool ProcesarRuedaEnHost(
        ControlScrollDiscord host, Control? destino, int delta)
    {
        if (delta == 0)
            return false;

        if (destino is not null &&
            host.ContieneControl(destino) &&
            host.DebeCederRuedaA(destino) &&
            ControlNativoPuedeDesplazarse(destino, host, delta))
        {
            return false;
        }

        host.DesplazarPorRueda(delta);
        return true;
    }

    private static bool ControlNativoPuedeDesplazarse(
        Control destino, ControlScrollDiscord host, int delta)
    {
        for (Control? actual = destino;
             actual is not null && !ReferenceEquals(actual, host);
             actual = actual.Parent)
        {
            Control? nativo = actual switch
            {
                TextBoxBase { Multiline: true } => actual,
                ListControl and not ComboBox => actual,
                _ => null
            };
            if (nativo is null)
                continue;
            return PuedeDesplazarseNativo(nativo, delta);
        }
        return false;
    }

    private static bool PuedeDesplazarseNativo(Control control, int delta)
    {
        if (delta == 0 || control.IsDisposed || !control.IsHandleCreated)
            return false;

        var info = new ScrollInfo
        {
            cbSize = (uint)Marshal.SizeOf<ScrollInfo>(),
            fMask = SifAll
        };
        if (!GetScrollInfo(control.Handle, SbVert, ref info))
            return false;
        if (info.nMax <= info.nMin)
            return false;

        var posicionMaxima = info.nMax - (int)info.nPage + 1;
        if (posicionMaxima <= info.nMin)
            return false;

        return delta > 0
            ? info.nPos > info.nMin
            : info.nPos < posicionMaxima;
    }

    private static Control? ObtenerControlEnPunto(Point punto)
    {
        try
        {
            var hwnd = WindowFromPoint(punto);
            var guarda = 0;
            while (hwnd != IntPtr.Zero && guarda++ < 64)
            {
                var control = Control.FromHandle(hwnd);
                if (control is not null)
                    return control;
                hwnd = GetParent(hwnd);
            }
        }
        catch
        {
            // Si falla la resolucion, se trata como si no hubiera control destino.
        }
        return null;
    }
}
