namespace TwitchTtsGui;

internal sealed class ThemedComboBox : ComboBox
{
    private const int WmPaint = 0x000F;

    public ThemedComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 34;
        FlatStyle = FlatStyle.Flat;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var isEdit = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;
        var highlighted = !isEdit &&
                          (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        using var background = new SolidBrush(
            highlighted ? UiColors.SelectedNavigation : UiColors.Input);
        e.Graphics.FillRectangle(background, e.Bounds);

        var itemText = e.Index >= 0 ? GetItemText(Items[e.Index]) : Text;
        TextRenderer.DrawText(
            e.Graphics,
            itemText,
            Font,
            new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 14), e.Bounds.Height),
            Enabled ? UiColors.Text : UiColors.Muted,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg == WmPaint && IsHandleCreated)
            PaintDropDownButton();
    }

    private void PaintDropDownButton()
    {
        using var graphics = Graphics.FromHwnd(Handle);
        var width = Math.Min(
            SystemInformation.VerticalScrollBarWidth + 4, ClientSize.Width);
        var bounds = new Rectangle(
            ClientSize.Width - width, 0, width, ClientSize.Height);
        using var background = new SolidBrush(UiColors.Input);
        graphics.FillRectangle(background, bounds);

        var centerX = bounds.Left + bounds.Width / 2;
        var centerY = bounds.Top + bounds.Height / 2;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var arrowPen = new Pen(Enabled ? UiColors.Muted : UiColors.Border, 1.6f);
        graphics.DrawLines(arrowPen, new[]
        {
            new Point(centerX - 4, centerY - 2),
            new Point(centerX, centerY + 2),
            new Point(centerX + 4, centerY - 2)
        });

        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        using var border = new Pen(Focused || DroppedDown ? UiColors.Accent : UiColors.Border);
        graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
}
