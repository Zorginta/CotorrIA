using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace TwitchTtsGui.VentanaNueva;

// Campo de texto de una linea con el texto centrado verticalmente.
// Reenvia las propiedades al TextBox nativo interior.
internal sealed class CampoTexto : Panel
{
    private readonly TextBox entrada = new();

    public CampoTexto()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        TabStop = false;
        AutoSize = false;

        entrada.AutoSize = false;
        entrada.BorderStyle = BorderStyle.None;
        entrada.Multiline = false;
        entrada.TabStop = true;
        entrada.BackColor = BackColor;
        entrada.ForeColor = ForeColor;
        entrada.Font = Font;

        Controls.Add(entrada);
        Click += (_, _) => entrada.Focus();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new string Text
    {
        get => entrada.Text;
        set => entrada.Text = value ?? "";
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MaxLength
    {
        get => entrada.MaxLength;
        set => entrada.MaxLength = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseSystemPasswordChar
    {
        get => entrada.UseSystemPasswordChar;
        set => entrada.UseSystemPasswordChar = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public HorizontalAlignment TextAlign
    {
        get => entrada.TextAlign;
        set => entrada.TextAlign = value;
    }

    public new event EventHandler? TextChanged
    {
        add => entrada.TextChanged += value;
        remove => entrada.TextChanged -= value;
    }

    public event EventHandler? AlPerderFoco
    {
        add => entrada.Leave += value;
        remove => entrada.Leave -= value;
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (entrada is not null)
            entrada.BackColor = BackColor;
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        if (entrada is not null)
            entrada.ForeColor = ForeColor;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (entrada is not null)
        {
            entrada.Font = Font;
            PosicionarEntrada();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PosicionarEntrada();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        PosicionarEntrada();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
            return;
        using var border = new Pen(UiColors.Border);
        e.Graphics.DrawRectangle(
            border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    private void PosicionarEntrada()
    {
        var margenVertical = Math.Max(1, LogicalToDeviceUnits(2));
        // Margen lateral simetrico (10 px logicos, como el texto de los desplegables):
        // deja aire a la izquierda y mantiene centrado el texto alineado al centro.
        var margenLateral = Math.Max(margenVertical, LogicalToDeviceUnits(10));
        var alto = entrada.PreferredHeight;
        var ancho = Math.Max(1, ClientSize.Width - margenLateral * 2);
        var y = Math.Max(0, (ClientSize.Height - alto) / 2);
        entrada.SetBounds(margenLateral, y, ancho, alto);
    }
}
