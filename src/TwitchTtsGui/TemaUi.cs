using System.Drawing.Text;
using System.Runtime.InteropServices;
using TwitchTtsApp;

namespace TwitchTtsGui;

internal readonly record struct PaletaTema(
    Color Background,
    Color Surface,
    Color RaisedSurface,
    Color Input,
    Color Text,
    Color Muted,
    Color Accent,
    Color AccentHover,
    Color SelectedNavigation,
    Color Border,
    Color PrimaryText,
    Color Success,
    Color Warning,
    Color Error);

internal static class UiColors
{
    public static Color Background => TemaUi.Paleta(TemaUi.UseDarkTheme).Background;
    public static Color Surface => TemaUi.Paleta(TemaUi.UseDarkTheme).Surface;
    public static Color RaisedSurface => TemaUi.Paleta(TemaUi.UseDarkTheme).RaisedSurface;
    public static Color Input => TemaUi.Paleta(TemaUi.UseDarkTheme).Input;
    public static Color Text => TemaUi.Paleta(TemaUi.UseDarkTheme).Text;
    public static Color Muted => TemaUi.Paleta(TemaUi.UseDarkTheme).Muted;
    public static Color Accent => TemaUi.Paleta(TemaUi.UseDarkTheme).Accent;
    public static Color AccentHover => TemaUi.Paleta(TemaUi.UseDarkTheme).AccentHover;
    public static Color SelectedNavigation => TemaUi.Paleta(TemaUi.UseDarkTheme).SelectedNavigation;
    public static Color Border => TemaUi.Paleta(TemaUi.UseDarkTheme).Border;
    public static Color PrimaryText => TemaUi.Paleta(TemaUi.UseDarkTheme).PrimaryText;
    public static Color Success => TemaUi.Paleta(TemaUi.UseDarkTheme).Success;
    public static Color Warning => TemaUi.Paleta(TemaUi.UseDarkTheme).Warning;
    public static Color Error => TemaUi.Paleta(TemaUi.UseDarkTheme).Error;
}

internal static class TemaUi
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int WmNcActivate = 0x0086;
    private const uint DwmColorDefault = 0xFFFFFFFF;
    private static readonly string uiFontFamily = GetUiFontFamily();
    private static readonly Dictionary<(float Size, FontStyle Style), Font> fontCache = new();

    public static bool UseDarkTheme { get; set; }

    public static PaletaTema Paleta(bool oscuro)
    {
        if (oscuro)
        {
            return new PaletaTema(
                Background: Color.FromArgb(23, 32, 27),
                Surface: Color.FromArgb(17, 24, 20),
                RaisedSurface: Color.FromArgb(34, 48, 40),
                Input: Color.FromArgb(18, 26, 22),
                Text: Color.FromArgb(230, 242, 234),
                Muted: Color.FromArgb(157, 179, 165),
                Accent: Color.FromArgb(74, 222, 128),
                AccentHover: Color.FromArgb(111, 231, 156),
                SelectedNavigation: Color.FromArgb(30, 56, 40),
                Border: Color.FromArgb(43, 57, 47),
                PrimaryText: Color.FromArgb(11, 26, 16),
                Success: Color.FromArgb(62, 207, 142),
                Warning: Color.FromArgb(242, 193, 78),
                Error: Color.FromArgb(255, 138, 138));
        }

        return new PaletaTema(
            Background: Color.FromArgb(255, 255, 255),
            Surface: Color.FromArgb(237, 245, 239),
            RaisedSurface: Color.FromArgb(226, 238, 230),
            Input: Color.FromArgb(243, 249, 245),
            Text: Color.FromArgb(20, 36, 26),
            Muted: Color.FromArgb(78, 99, 85),
            Accent: Color.FromArgb(24, 117, 63),
            AccentHover: Color.FromArgb(18, 96, 48),
            SelectedNavigation: Color.FromArgb(214, 233, 220),
            Border: Color.FromArgb(218, 231, 222),
            PrimaryText: Color.FromArgb(255, 255, 255),
            Success: Color.FromArgb(20, 108, 67),
            Warning: Color.FromArgb(138, 90, 0),
            Error: Color.FromArgb(179, 38, 30));
    }

    public static Font UiFont(float size, FontStyle style = FontStyle.Regular)
    {
        var key = (size, style);
        if (!fontCache.TryGetValue(key, out var font))
        {
            font = new Font(uiFontFamily, size, style);
            fontCache[key] = font;
        }

        return font;
    }

    public static void ApplyWindowTheme(Form form)
    {
        if (form.IsHandleCreated)
            ApplyImmersiveTheme(form.Handle);
    }

    public static void ApplyImmersiveTheme(IntPtr handle)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10))
            return;

        var darkMode = UseDarkTheme ? 1 : 0;
        if (DwmSetWindowAttribute(
                handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int)) != 0)
            _ = DwmSetWindowAttribute(
                handle, DwmwaUseImmersiveDarkModeLegacy, ref darkMode, sizeof(int));

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var captionColor = UseDarkTheme
                ? ToDwmColor(UiColors.Background)
                : DwmColorDefault;
            var textColor = UseDarkTheme
                ? ToDwmColor(UiColors.Text)
                : DwmColorDefault;
            _ = DwmSetWindowAttribute(
                handle, DwmwaCaptionColor, ref captionColor, sizeof(uint));
            _ = DwmSetWindowAttribute(
                handle, DwmwaTextColor, ref textColor, sizeof(uint));
        }

        _ = SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x0027);
    }

    private static uint ToDwmColor(Color color) =>
        (uint)(color.R | color.G << 8 | color.B << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr window,
        int attribute,
        ref int value,
        int valueSize);

    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
    private static extern int DwmSetWindowAttribute(
        IntPtr window,
        int attribute,
        ref uint value,
        int valueSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(
        IntPtr window,
        int message,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    private static void ForzarRedibujadoMarco(IntPtr handle)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10) || handle == IntPtr.Zero)
            return;

        var activa = GetActiveWindow() == handle;
        _ = SendMessage(
            handle, WmNcActivate, activa ? IntPtr.Zero : (IntPtr)1, IntPtr.Zero);
        _ = SendMessage(
            handle, WmNcActivate, activa ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
    }

    public static void ApplyTheme(Form form)
    {
        form.BackColor = UiColors.Background;
        form.ForeColor = UiColors.Text;
        foreach (Control control in form.Controls)
            ThemeControlTree(control, UiColors.Background, UiColors.Surface,
                UiColors.Text, UiColors.Muted);
    }

    public static void ToggleTheme(
        AppConfig config, IWin32Window? owner, Action applyTheme, Action? guardar = null)
    {
        var nextTheme = !UseDarkTheme;
        config.UseDarkTheme = nextTheme;
        try
        {
            (guardar ?? config.Save)();
        }
        catch (Exception ex)
        {
            config.UseDarkTheme = UseDarkTheme;
            MessageBox.Show(owner, ex.Message, "No se pudo guardar el tema",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        UseDarkTheme = nextTheme;
        applyTheme();
    }

    public static IReadOnlyDictionary<Color, Color> CrearMapaFondo(bool destinoOscuro)
    {
        var origen = Paleta(!destinoOscuro);
        var destino = Paleta(destinoOscuro);
        return CrearMapa(
            (origen.Background, destino.Background),
            (origen.Surface, destino.Surface),
            (origen.RaisedSurface, destino.RaisedSurface),
            (origen.Input, destino.Input),
            (origen.SelectedNavigation, destino.SelectedNavigation),
            (origen.Border, destino.Border),
            (origen.Accent, destino.Accent),
            (origen.AccentHover, destino.AccentHover));
    }

    public static IReadOnlyDictionary<Color, Color> CrearMapaTexto(bool destinoOscuro)
    {
        var origen = Paleta(!destinoOscuro);
        var destino = Paleta(destinoOscuro);
        return CrearMapa(
            (origen.Text, destino.Text),
            (origen.Muted, destino.Muted),
            (origen.Accent, destino.Accent),
            (origen.AccentHover, destino.AccentHover),
            (origen.PrimaryText, destino.PrimaryText),
            (origen.Success, destino.Success),
            (origen.Warning, destino.Warning),
            (origen.Error, destino.Error));
    }

    private static Dictionary<Color, Color> CrearMapa(
        params (Color Origen, Color Destino)[] pares)
    {
        var mapa = new Dictionary<Color, Color>();
        foreach (var (origen, destino) in pares)
        {
            var clave = NormalizarColor(origen);
            if (mapa.TryGetValue(clave, out var existente))
            {
                if (existente.ToArgb() != destino.ToArgb())
                    throw new InvalidOperationException("La paleta del tema tiene colores ambiguos.");
                continue;
            }

            mapa[clave] = destino;
        }

        return mapa;
    }

    private static Color NormalizarColor(Color color) => Color.FromArgb(color.ToArgb());

    public static void AplicarTemaVivo(Control raiz)
    {
        ArgumentNullException.ThrowIfNull(raiz);
        if (raiz.IsDisposed || raiz.Disposing)
            return;

        var mapaFondo = CrearMapaFondo(UseDarkTheme);
        var mapaTexto = CrearMapaTexto(UseDarkTheme);
        var formulario = raiz as Form;
        if (formulario is not null)
            formulario.SuspendLayout();
        try
        {
            AplicarTemaVivoRecursivo(raiz, mapaFondo, mapaTexto);
        }
        finally
        {
            if (formulario is not null && !formulario.IsDisposed && !formulario.Disposing)
                formulario.ResumeLayout(false);
        }

        if (formulario is not null)
        {
            ApplyWindowTheme(formulario);
            if (formulario.IsHandleCreated)
                ForzarRedibujadoMarco(formulario.Handle);
        }
    }

    private static void AplicarTemaVivoRecursivo(
        Control control,
        IReadOnlyDictionary<Color, Color> mapaFondo,
        IReadOnlyDictionary<Color, Color> mapaTexto)
    {
        if (control.IsDisposed || control.Disposing)
            return;

        if (IntentarMapearColor(mapaFondo, control.BackColor, out var nuevoFondo))
            control.BackColor = nuevoFondo;
        if (IntentarMapearColor(mapaTexto, control.ForeColor, out var nuevoTexto))
            control.ForeColor = nuevoTexto;

        if (control is Button boton)
        {
            var flat = boton.FlatAppearance;
            if (IntentarMapearColor(mapaFondo, flat.BorderColor, out var nuevoBorde))
                flat.BorderColor = nuevoBorde;
            if (IntentarMapearColor(mapaFondo, flat.MouseOverBackColor, out var nuevoHover))
                flat.MouseOverBackColor = nuevoHover;
            if (IntentarMapearColor(mapaFondo, flat.MouseDownBackColor, out var nuevoDown))
                flat.MouseDownBackColor = nuevoDown;
        }
        else if (control is LinkLabel enlace)
        {
            if (IntentarMapearColor(mapaTexto, enlace.LinkColor, out var nuevoLink))
                enlace.LinkColor = nuevoLink;
            if (IntentarMapearColor(mapaTexto, enlace.ActiveLinkColor, out var nuevoActivo))
                enlace.ActiveLinkColor = nuevoActivo;
            if (IntentarMapearColor(mapaTexto, enlace.VisitedLinkColor, out var nuevoVisitado))
                enlace.VisitedLinkColor = nuevoVisitado;
            var colorTexto = UiColors.Text;
            if (enlace.ForeColor.ToArgb() != colorTexto.ToArgb())
                enlace.ForeColor = colorTexto;
        }

        if (control is ListBox ||
            control is TextBoxBase { Multiline: true } ||
            control is ScrollableControl { AutoScroll: true })
        {
            ApplyScrollbarTheme(control);
        }

        control.Invalidate();

        foreach (Control hijo in control.Controls)
            AplicarTemaVivoRecursivo(hijo, mapaFondo, mapaTexto);
    }

    private static bool IntentarMapearColor(
        IReadOnlyDictionary<Color, Color> mapa, Color actual, out Color nuevo)
    {
        nuevo = actual;
        if (actual.IsEmpty || actual.A == 0)
            return false;

        var clave = NormalizarColor(actual);
        if (!mapa.TryGetValue(clave, out var destino))
            return false;
        if (destino.ToArgb() == clave.ToArgb())
            return false;

        nuevo = destino;
        return true;
    }

    public static void ApplyDataGridTheme(DataGridView grid)
    {
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.RowTemplate.Height = 34;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
        grid.BackgroundColor = UiColors.Background;
        grid.GridColor = UiColors.Border;
        grid.DefaultCellStyle.BackColor = UiColors.RaisedSurface;
        grid.DefaultCellStyle.ForeColor = UiColors.Text;
        grid.DefaultCellStyle.SelectionBackColor = UiColors.SelectedNavigation;
        grid.DefaultCellStyle.SelectionForeColor = UiColors.Accent;
        grid.DefaultCellStyle.Font = UiFont(10f);
        grid.ColumnHeadersDefaultCellStyle.BackColor = UiColors.Surface;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiColors.Text;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = UiColors.Surface;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = UiColors.Text;
        grid.ColumnHeadersDefaultCellStyle.Font = UiFont(10.5f, FontStyle.Bold);
        grid.RowsDefaultCellStyle.BackColor = UiColors.RaisedSurface;
        grid.RowsDefaultCellStyle.ForeColor = UiColors.Text;
        grid.AlternatingRowsDefaultCellStyle.BackColor = UiColors.Surface;
        grid.AlternatingRowsDefaultCellStyle.ForeColor = UiColors.Text;

        foreach (DataGridViewColumn column in grid.Columns)
        {
            column.DefaultCellStyle.BackColor = UiColors.RaisedSurface;
            column.DefaultCellStyle.ForeColor = UiColors.Text;
            column.DefaultCellStyle.SelectionBackColor = UiColors.SelectedNavigation;
            column.DefaultCellStyle.SelectionForeColor = UiColors.Accent;
            column.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
        }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? subAppName, string? subIdList);

    // Barras de scroll oscuras (o claras) segun el tema.
    public static void ApplyScrollbarTheme(Control control)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10))
            return;

        void Apply()
        {
            try
            {
                _ = SetWindowTheme(
                    control.Handle, UseDarkTheme ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch (Exception)
            {
                // Es solo estetico: si falla, queda la barra de scroll del sistema.
            }
        }

        if (control.IsHandleCreated)
            Apply();
        else
            control.HandleCreated += (_, _) => Apply();
    }

    public static void ThemeControlTree(
        Control control, Color background, Color panel, Color text, Color muted)
    {
        var tag = control.Tag?.ToString();
        control.BackColor = tag is "surface" or "card" or "actionBar"
            ? panel
            : tag is "numericInput" or "inputSurface"
                ? UiColors.Input
                : control is Label
                    ? Color.Transparent
                    : control is TableLayoutPanel or FlowLayoutPanel or Panel
                        ? control.Parent?.BackColor ?? background
                        : panel;
        control.Font = control is Label fontLabel
            ? fontLabel.Tag?.ToString() switch
            {
                "field" => UiFont(10.5f, FontStyle.Bold),
                "hint" => UiFont(9.5f),
                "section" => UiFont(13f, FontStyle.Bold),
                "brandTitle" => UiFont(12.5f, FontStyle.Bold),
                "brandSubtitle" => UiFont(9.5f, FontStyle.Bold),
                "pageTitle" => UiFont(22f, FontStyle.Bold),
                "pageSubtitle" => UiFont(10.5f),
                _ => UiFont(10.5f)
            }
            : UiFont(10.5f);
        control.ForeColor = control is Label label
            ? label.Tag?.ToString() switch
            {
                "hint" or "pageSubtitle" or "brandSubtitle" => muted,
                "section" => UiColors.Accent,
                _ => text
            }
            : text;

        if (control is TextBox textBox)
        {
            textBox.BackColor = UiColors.Input;
            textBox.ForeColor = text;
            textBox.Font = UiFont(11f);
            textBox.BorderStyle = textBox.Tag?.ToString() == "numericEditor"
                ? BorderStyle.None
                : BorderStyle.FixedSingle;
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.BackColor = UiColors.Input;
            comboBox.ForeColor = text;
            comboBox.Font = UiFont(11f);
            comboBox.FlatStyle = FlatStyle.Flat;
        }
        else if (control is NumericUpDown numeric)
        {
            numeric.BackColor = UiColors.Input;
            numeric.ForeColor = text;
            numeric.Font = UiFont(11f);
        }
        else if (control is Button button)
        {
            var isNumericStep = button.Tag?.ToString() == "numericStep";
            var isPrimary = button.Tag?.ToString() is "primary" or "connected";
            button.BackColor = isNumericStep
                ? UiColors.RaisedSurface
                : isPrimary ? UiColors.Accent : UiColors.RaisedSurface;
            button.ForeColor = isNumericStep
                ? UiColors.Text
                : isPrimary ? UiColors.PrimaryText : text;
            if (isNumericStep)
                button.Font = UiFont(10.5f, FontStyle.Bold);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = isPrimary || isNumericStep ? 0 : 1;
            button.FlatAppearance.BorderColor = isPrimary ? UiColors.Accent : UiColors.Border;
            button.FlatAppearance.MouseOverBackColor =
                isNumericStep
                    ? UiColors.SelectedNavigation
                    : isPrimary ? UiColors.AccentHover : UiColors.SelectedNavigation;
            button.FlatAppearance.MouseDownBackColor =
                isPrimary || isNumericStep
                    ? UiColors.AccentHover
                    : UiColors.SelectedNavigation;
        }
        else if (control is LinkLabel linkLabel)
        {
            linkLabel.LinkColor = UiColors.Accent;
            linkLabel.ActiveLinkColor = UiColors.AccentHover;
            linkLabel.VisitedLinkColor = UiColors.Accent;
        }
        else if (control is CheckBox checkBox)
        {
            checkBox.BackColor = checkBox.Parent?.BackColor ?? panel;
            checkBox.ForeColor = text;
            checkBox.FlatStyle = FlatStyle.Flat;
            checkBox.FlatAppearance.BorderColor = UiColors.Border;
            checkBox.FlatAppearance.CheckedBackColor = UiColors.Accent;
        }
        else if (control is ListBox listBox)
        {
            listBox.BackColor = UiColors.Input;
            listBox.ForeColor = text;
        }

        if (control is ListBox || control is ScrollableControl { AutoScroll: true })
            ApplyScrollbarTheme(control);
        if (tag is "card" or "numericInput" or "inputSurface" or "actionBar")
            control.Invalidate();

        foreach (Control child in control.Controls)
            ThemeControlTree(child, background, panel, text, muted);
    }

    private static string GetUiFontFamily()
    {
        using var installedFonts = new InstalledFontCollection();
        return installedFonts.Families.Any(font =>
                   font.Name.Equals("Segoe UI Variable", StringComparison.OrdinalIgnoreCase))
            ? "Segoe UI Variable"
            : SystemFonts.MessageBoxFont?.FontFamily.Name ?? "Segoe UI";
    }
}
