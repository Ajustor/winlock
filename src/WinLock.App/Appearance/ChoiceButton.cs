using System.Drawing.Drawing2D;

namespace WinLock.App.Appearance;

/// <summary>What a button shows, apart from its state.</summary>
internal enum ChoiceLook
{
    Text,

    /// <summary>A square of the background colour of the button.</summary>
    Swatch,

    /// <summary>A short line, for a place on the screen.</summary>
    Place,
}

/// <summary>One of several exclusive choices, displayed as a button that stays down.</summary>
internal sealed class ChoiceButton : RadioButton
{
    private readonly ChoiceLook _look;

    /// <param name="look">Without a text, set the accessible name.</param>
    public ChoiceButton(ChoiceLook look)
    {
        _look = look;
        Appearance = System.Windows.Forms.Appearance.Button;
        UseMnemonic = false;
    }

    protected override void OnPaint(PaintEventArgs pevent) =>
        ChoicePainter.Paint(pevent.Graphics, this, _look, Checked, Focused && ShowFocusCues);
}

/// <summary>A model: down while the choices are exactly its own.</summary>
internal sealed class ModelButton : CheckBox
{
    public ModelButton()
    {
        Appearance = System.Windows.Forms.Appearance.Button;
        AutoCheck = false;
        UseMnemonic = false;
    }

    /// <summary>As wide as a <see cref="ChoiceButton"/>, which leaves more room around its text.</summary>
    public override Size GetPreferredSize(Size proposedSize) =>
        base.GetPreferredSize(proposedSize) + new Size(LogicalToDeviceUnits(16), 0);

    protected override void OnPaint(PaintEventArgs pevent) =>
        ChoicePainter.Paint(pevent.Graphics, this, ChoiceLook.Text, Checked, Focused && ShowFocusCues);
}

internal static class ChoicePainter
{
    public static Color Accent => SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(0x00, 0x5F, 0xB8);

    private static Color OnAccent => SystemInformation.HighContrast ? SystemColors.HighlightText : Color.White;

    private static Color Edge => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(0x8A, 0x8A, 0x8A);

    public static void Paint(Graphics graphics, Control button, ChoiceLook look, bool isChosen, bool isFocused)
    {
        var unit = button.LogicalToDeviceUnits(1);
        var area = button.ClientRectangle;
        graphics.Clear(button.Parent?.BackColor ?? SystemColors.Control);
        if (look == ChoiceLook.Swatch)
        {
            if (isChosen)
            {
                using var ring = new Pen(Accent, 3 * unit) { Alignment = PenAlignment.Inset };
                graphics.DrawRectangle(ring, 0, 0, area.Width - 1, area.Height - 1);
            }

            area.Inflate(-4 * unit, -4 * unit);
        }

        var fill = look == ChoiceLook.Swatch ? button.BackColor : isChosen ? Accent : SystemColors.Window;
        var ink = look == ChoiceLook.Swatch
            ? (fill.GetBrightness() < 0.5f ? Color.White : Color.Black)
            : isChosen ? OnAccent : SystemColors.WindowText;
        using (var background = new SolidBrush(fill))
        using (var edge = new Pen(look != ChoiceLook.Swatch && isChosen ? Accent : Edge, unit) { Alignment = PenAlignment.Inset })
        {
            graphics.FillRectangle(background, area);
            graphics.DrawRectangle(edge, area.X, area.Y, area.Width - 1, area.Height - 1);
        }

        if (look == ChoiceLook.Text)
        {
            const TextFormatFlags centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(graphics, button.Text, button.Font, area, ink, centered);
        }
        else if (look == ChoiceLook.Place)
        {
            var line = new Size(20 * unit, 4 * unit);
            using var brush = new SolidBrush(ink);
            graphics.FillRectangle(
                brush, area.X + ((area.Width - line.Width) / 2), area.Y + ((area.Height - line.Height) / 2), line.Width, line.Height);
        }

        if (isFocused)
        {
            area.Inflate(-3 * unit, -3 * unit);
            using var focus = new Pen(ink, unit) { DashStyle = DashStyle.Dot };
            graphics.DrawRectangle(focus, area.X, area.Y, area.Width - 1, area.Height - 1);
        }
    }
}
