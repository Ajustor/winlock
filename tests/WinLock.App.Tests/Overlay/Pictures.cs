using System.Drawing;
using System.Drawing.Imaging;
using WinLock.App.Overlay;
using WinLock.Application.Appearance;

namespace WinLock.App.Tests.Overlay;

/// <summary>Pictures made for the tests.</summary>
internal static class Pictures
{
    public static byte[] Save(Bitmap bitmap, ImageFormat format)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, format);
        return stream.ToArray();
    }

    public static byte[] Create(int width, int height, Func<int, int, Color> colorAt, ImageFormat format)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, colorAt(x, y));
            }
        }

        return Save(bitmap, format);
    }

    public static PixelImage Decode(byte[] file, int maxSide = 3840)
    {
        if (!PictureHeader.TryRead(file, out var header))
        {
            throw new ArgumentException("Not a picture.", nameof(file));
        }

        return PixelImage.Decode(file, header, maxSide);
    }

    public static PixelImage Plain(Color color) => Decode(Create(16, 9, (_, _) => color, ImageFormat.Png));
}
