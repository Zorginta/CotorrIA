using System.Diagnostics;
using TwitchTtsApp;

namespace TwitchTtsGui.VentanaNueva;

internal sealed class PestanaLogs : UserControl
{
    private const string TextoAyuda =
        "Se guarda un archivo por día y se conservan 7 días. " +
        "Incluyen eventos, códigos de error y nombres de usuario, nunca claves ni mensajes del chat.";
    private const string TextoError = "No se pudo abrir la carpeta de logs";

    private readonly EstilosAjustes estilos;
    private readonly Label estado = new();

    public PestanaLogs()
    {
        estilos = new EstilosAjustes(this);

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

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };
        TemaScrollbars.Aplicar(scroll);

        var columna = new ColumnaAjustes
        {
            Dock = DockStyle.Top,
            Padding = new Padding(Escalar(16), Escalar(12), Escalar(16), Escalar(12)),
            Margin = Padding.Empty,
            BackColor = UiColors.Background
        };

        var fuenteTitulo = new Font(Font, FontStyle.Bold);

        var titulo = new Label
        {
            Text = "Logs",
            AutoSize = true,
            Font = fuenteTitulo,
            ForeColor = UiColors.Text,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(6))
        };

        var ayuda = new Label
        {
            Text = TextoAyuda,
            AutoSize = true,
            ForeColor = UiColors.Muted,
            BackColor = Color.Transparent,
            Margin = new Padding(0, Escalar(2), 0, Escalar(10))
        };

        var abrirCarpeta = BotonesNuevos.Crear("Abrir carpeta de logs");
        abrirCarpeta.Name = "abrirCarpetaLogs";
        abrirCarpeta.Margin = new Padding(0, 0, 0, Escalar(10));
        abrirCarpeta.Click += (_, _) => AbrirCarpetaLogs();

        estado.Name = "estadoLogs";
        estado.AutoSize = false;
        estado.Height = Escalar(40);
        estado.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        estado.AutoEllipsis = true;
        estado.TextAlign = ContentAlignment.MiddleLeft;
        estado.ForeColor = UiColors.Muted;
        estado.BackColor = Color.Transparent;
        estado.Margin = Padding.Empty;

        columna.AgregarSuelto(titulo);
        columna.AgregarSuelto(ayuda);
        columna.AgregarSuelto(abrirCarpeta);
        columna.AgregarSuelto(estado);

        void AjustarAlineacion()
        {
            if (IsDisposed || scroll.IsDisposed || columna.IsDisposed)
                return;

            var disponible = scroll.ClientSize.Width;
            if (disponible <= 0)
                return;

            var paddingColumna = EstilosAjustes.CalcularPaddingColumna(
                this,
                columna.Padding,
                disponible,
                out _);

            if (columna.Padding != paddingColumna)
                columna.Padding = paddingColumna;
        }

        scroll.ClientSizeChanged += (_, _) => AjustarAlineacion();
        AjustarAlineacion();

        scroll.Controls.Add(columna);
        root.Controls.Add(scroll, 0, 0);
        Controls.Add(root);

        columna.FinalizarConstruccion();
        AjustarAlineacion();
    }

    private int Escalar(int pixelesLogicos) => estilos.Escalar(pixelesLogicos);

    private void AbrirCarpetaLogs()
    {
        estado.Text = "";
        try
        {
            var logsDirectory = Path.Combine(AppConfig.ConfigDirectory, "logs");
            Directory.CreateDirectory(logsDirectory);
            Process.Start(new ProcessStartInfo(logsDirectory) { UseShellExecute = true });
        }
        catch
        {
            estado.Text = TextoError;
        }
    }
}
