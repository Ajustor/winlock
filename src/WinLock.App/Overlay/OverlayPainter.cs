using System.Drawing.Drawing2D;
using WinLock.Domain;

namespace WinLock.App.Overlay;

/// <summary>
/// The only drawing of the lock screen, for the black windows and for the preview. Everything is in physical
/// pixels of the monitor: the preview puts a scale on the <see cref="Graphics"/>.
/// </summary>
internal static class OverlayPainter
{
    /// <summary>Background alone, for the monitors without text.</summary>
    public static void PaintBackground(Graphics graphics, Backdrop backdrop, Size monitor)
    {
        if (backdrop.Picture is not { } picture)
        {
            graphics.Clear(ToColor(backdrop.Color));
            return;
        }

        // Copied: the picture already has the size of the monitor, or that of the preview.
        var state = graphics.Save();
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(
            picture, new Rectangle(Point.Empty, monitor), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel);
        graphics.Restore(state);
    }

    /// <param name="graphics">Target.</param>
    /// <param name="backdrop">Background, colours and choices of the user.</param>
    /// <param name="monitor">Physical pixels.</param>
    /// <param name="dpi">96 at 100 % scale.</param>
    /// <param name="now">Local time.</param>
    /// <param name="releaseIn">Seconds before the automatic release of a debug build.</param>
    public static void Paint(Graphics graphics, Backdrop backdrop, Size monitor, uint dpi, DateTime now, int? releaseIn)
    {
        PaintBackground(graphics, backdrop, monitor);

        var lines = OverlayLayout.Place(
            graphics, backdrop.Settings, OverlayText.Create(backdrop.Settings, now, releaseIn), monitor, dpi);
        var shift = OverlayText.Shift(now) * dpi / 96f;
        using var text = new SolidBrush(ToColor(backdrop.TextColor));
        using var notice = new SolidBrush(ToColor(backdrop.NoticeColor));
        using var format = OverlayLayout.CreateFormat();
        foreach (var line in lines)
        {
            using var font = new Font(line.FontName, line.FontSize, GraphicsUnit.Pixel);
            var box = line.Box;
            box.Offset(shift, shift);
            var isNotice = line.Kind == OverlayLineKind.Notice;
            if (isNotice && backdrop.HasPlate)
            {
                var padding = box.Height / 4;
                graphics.FillRectangle(Brushes.Black, box.X - padding, box.Y, box.Width + (2 * padding), box.Height);
            }

            // In the middle of its line. Clipped, since stacked accents could otherwise cover the notices.
            var state = graphics.Save();
            if (line.Kind == OverlayLineKind.Message)
            {
                graphics.IntersectClip(RectangleF.Inflate(box, box.Height, 0));
            }

            var y = box.Y + ((box.Height - font.GetHeight(graphics)) / 2);
            graphics.DrawString(line.Text, font, isNotice ? notice : text, box.X, y, format);
            graphics.Restore(state);
        }
    }

    private static Color ToColor(Rgb color) => Color.FromArgb(color.Red, color.Green, color.Blue);
}
