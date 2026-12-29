using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>Captures en mémoire du moniteur principal. Rien n'est écrit sur disque : seuls des pourcentages sortent d'ici.</summary>
internal static class ScreenCapture
{
    private const uint SourceCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;

    public static IEnumerable<(string Name, Func<Bitmap> Capture)> Methods(MonitorArea monitor) =>
    [
        ("GDI BitBlt", () => CaptureWithGdi(monitor.Bounds, SourceCopy)),
        ("GDI BitBlt + CAPTUREBLT", () => CaptureWithGdi(monitor.Bounds, SourceCopy | CaptureBlt)),
        ("DXGI Desktop Duplication", () => DesktopDuplication.Capture(monitor.Handle)),
    ];

    /// <returns>Part des points de la zone proches de la couleur attendue, et part de points noirs sur toute l'image.</returns>
    public static (double Match, double Black) Measure(Bitmap image, Rectangle area, Color expected)
    {
        const int tolerance = 40;
        return (
            Share(image, area, pixel =>
                Math.Abs(pixel.R - expected.R) <= tolerance
                && Math.Abs(pixel.G - expected.G) <= tolerance
                && Math.Abs(pixel.B - expected.B) <= tolerance),
            Share(image, new Rectangle(Point.Empty, image.Size), pixel => pixel is { R: 0, G: 0, B: 0 }));
    }

    private static double Share(Bitmap image, Rectangle area, Func<Color, bool> matches)
    {
        const int steps = 40;
        area.Intersect(new Rectangle(Point.Empty, image.Size));
        if (area.IsEmpty)
        {
            return 0;
        }

        var hits = 0;
        for (var i = 0; i < steps * steps; i++)
        {
            var x = area.Left + (((2 * (i % steps)) + 1) * area.Width / (2 * steps));
            var y = area.Top + (((2 * (i / steps)) + 1) * area.Height / (2 * steps));
            hits += matches(image.GetPixel(x, y)) ? 1 : 0;
        }

        return (double)hits / (steps * steps);
    }

    private static Bitmap CaptureWithGdi(Rectangle area, uint operation)
    {
        var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        var target = graphics.GetHdc();
        var source = NativeMethods.GetDC(0);
        try
        {
            if (source == 0 || !NativeMethods.BitBlt(target, 0, 0, area.Width, area.Height, source, area.X, area.Y, operation))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "BitBlt a échoué.");
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(0, source);
            graphics.ReleaseHdc(target);
        }

        return bitmap;
    }
}
