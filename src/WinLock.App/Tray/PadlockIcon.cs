using System.Drawing.Drawing2D;

namespace WinLock.App.Tray;

/// <summary>White padlock with a dark outline, readable on light and dark taskbars.</summary>
internal sealed class PadlockIcon : IDisposable
{
    private static readonly Color Fill = Color.White;
    private static readonly Color Outline = Color.FromArgb(0x20, 0x20, 0x20);

    private readonly nint _handle;

    public PadlockIcon(int size)
    {
        using var bitmap = Draw(size);
        _handle = bitmap.GetHicon();
        Icon = Icon.FromHandle(_handle);
    }

    public Icon Icon { get; }

    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Drawn on a 16 x 16 grid.
        graphics.ScaleTransform(size / 16f, size / 16f);
        using var fill = new SolidBrush(Fill);
        using var dark = new SolidBrush(Outline);

        using var shackle = new GraphicsPath();
        shackle.AddLine(5f, 8f, 5f, 5f);
        shackle.AddArc(5f, 2f, 6f, 6f, 180, 180);
        shackle.AddLine(11f, 5f, 11f, 8f);
        using var shackleOutline = new Pen(Outline, 3.6f);
        using var shackleFill = new Pen(Fill, 1.6f);
        graphics.DrawPath(shackleOutline, shackle);
        graphics.DrawPath(shackleFill, shackle);

        graphics.FillRectangle(dark, 2f, 7f, 12f, 9f);
        graphics.FillRectangle(fill, 3f, 8f, 10f, 7f);
        graphics.FillRectangle(dark, 7f, 10f, 2f, 3f);
        return bitmap;
    }

    public void Dispose()
    {
        Icon.Dispose();
        _ = NativeMethods.DestroyIcon(_handle);
    }
}
