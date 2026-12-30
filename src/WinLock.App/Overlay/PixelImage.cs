using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WinLock.Application.Appearance;

namespace WinLock.App.Overlay;

/// <summary>
/// Opaque pixels, never changed once made: any thread can read them. Decoding and scaling can take hundreds
/// of milliseconds: never on the way to a lock.
/// </summary>
/// <remarks>
/// Graphics.DrawImage would do the scaling, but GDI+ runs only one at a time in a process: the black windows
/// would wait for it before their first painting.
/// </remarks>
internal sealed class PixelImage
{
    private const PixelFormat Argb = PixelFormat.Format32bppArgb;

    // 0xAARRGGBB, line by line, without padding.
    private readonly int[] _pixels;

    private PixelImage(int[] pixels, Size size)
    {
        _pixels = pixels;
        Size = size;
    }

    public Size Size { get; }

    /// <param name="Turns">Quarter turns to the right.</param>
    /// <param name="IsMirrored">Left and right are swapped before turning.</param>
    private readonly record struct Orientation(int Turns, bool IsMirrored);

    /// <summary>Decodes a picture whose header was already checked against the limits of the caller.</summary>
    /// <param name="file">JPEG or PNG. Untrusted.</param>
    /// <param name="header">Read from this file.</param>
    /// <param name="maxSide">The result is scaled down to this width and height, never up.</param>
    /// <exception cref="ArgumentException">Damaged picture.</exception>
    /// <exception cref="ExternalException">Damaged picture.</exception>
    /// <exception cref="OutOfMemoryException">Damaged picture, or really no memory.</exception>
    public static unsafe PixelImage Decode(byte[] file, PictureHeader header, int maxSide)
    {
        using var stream = new MemoryStream(file, writable: false);
        using var bitmap = new Bitmap(stream);
        if (bitmap.Width != header.Width || bitmap.Height != header.Height)
        {
            throw new ArgumentException("The decoder found another size than the header.");
        }

        var ratio = Math.Min(1, (double)maxSide / Math.Max(bitmap.Width, bitmap.Height));
        var size = new Size(
            Math.Max(1, (int)Math.Round(bitmap.Width * ratio)), Math.Max(1, (int)Math.Round(bitmap.Height * ratio)));
        var orientation = ReadOrientation(bitmap);
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, Argb);
        try
        {
            if (data.Stride != data.Width * 4)
            {
                throw new ArgumentException("Unexpected padding.");
            }

            var source = new ReadOnlySpan<int>((void*)data.Scan0, data.Width * data.Height);
            var pixels = Resample(source, new Size(data.Width, data.Height), new RectangleF(0, 0, data.Width, data.Height), size);
            return Orient(pixels, size, orientation);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>Fills the size and cuts what exceeds, evenly on both sides.</summary>
    public PixelImage Cover(Size size)
    {
        var scale = Math.Min((float)Size.Width / size.Width, (float)Size.Height / size.Height);
        var kept = new SizeF(size.Width * scale, size.Height * scale);
        var origin = new PointF((Size.Width - kept.Width) / 2, (Size.Height - kept.Height) / 2);
        return new PixelImage(Resample(_pixels, Size, new RectangleF(origin, kept), size), size);
    }

    /// <summary>0xAARRGGBB.</summary>
    public int this[int x, int y] => _pixels[(y * Size.Width) + x];

    /// <summary>Value of each channel once the picture is darkened.</summary>
    /// <param name="percent">Part of black.</param>
    public static byte[] DarkeningTable(int percent) =>
        [.. Enumerable.Range(0, 256).Select(value => (byte)((value * (100 - percent) + 50) / 100))];

    public unsafe Bitmap ToBitmap(int darkening)
    {
        var table = DarkeningTable(darkening);
        var bitmap = new Bitmap(Size.Width, Size.Height, PixelFormat.Format32bppPArgb);
        try
        {
            var data = bitmap.LockBits(new Rectangle(Point.Empty, Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var target = new Span<int>((void*)data.Scan0, _pixels.Length);
            for (var i = 0; i < target.Length; i++)
            {
                var pixel = _pixels[i];
                target[i] = Pack(table[(byte)(pixel >> 16)], table[(byte)(pixel >> 8)], table[(byte)pixel]);
            }

            bitmap.UnlockBits(data);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private static int Pack(int red, int green, int blue) => (0xFF << 24) | (red << 16) | (green << 8) | blue;

    /// <summary>Averages when it reduces, interpolates when it enlarges: a triangle filter on each axis.</summary>
    /// <param name="source">What is transparent becomes black.</param>
    /// <param name="sourceSize">Size of the source.</param>
    /// <param name="kept">Part of the source to use.</param>
    /// <param name="size">Size of the result.</param>
    private static int[] Resample(ReadOnlySpan<int> source, Size sourceSize, RectangleF kept, Size size)
    {
        var columns = Weigh(sourceSize.Width, kept.X, kept.Width, size.Width);
        var rows = Weigh(sourceSize.Height, kept.Y, kept.Height, size.Height);

        // Only the lines that count.
        var firstRow = rows[0].First;
        var narrowed = new int[(rows[^1].First + rows[^1].Weights.Length - firstRow) * size.Width];
        for (var row = 0; row < narrowed.Length / size.Width; row++)
        {
            var line = source.Slice((firstRow + row) * sourceSize.Width, sourceSize.Width);
            var output = narrowed.AsSpan(row * size.Width, size.Width);
            for (var x = 0; x < output.Length; x++)
            {
                var (first, weights) = columns[x];
                int red = Half, green = Half, blue = Half;
                for (var i = 0; i < weights.Length; i++)
                {
                    var pixel = line[first + i];
                    var alpha = pixel >>> 24;
                    var weight = alpha == 0xFF ? weights[i] : weights[i] * alpha / 0xFF;
                    red += (byte)(pixel >> 16) * weight;
                    green += (byte)(pixel >> 8) * weight;
                    blue += (byte)pixel * weight;
                }

                output[x] = Pack(red >> WeightBits, green >> WeightBits, blue >> WeightBits);
            }
        }

        var result = new int[size.Width * size.Height];
        for (var y = 0; y < size.Height; y++)
        {
            var (first, weights) = rows[y];
            var output = result.AsSpan(y * size.Width, size.Width);
            for (var x = 0; x < output.Length; x++)
            {
                int red = Half, green = Half, blue = Half;
                for (var i = 0; i < weights.Length; i++)
                {
                    var pixel = narrowed[((first - firstRow + i) * size.Width) + x];
                    red += (byte)(pixel >> 16) * weights[i];
                    green += (byte)(pixel >> 8) * weights[i];
                    blue += (byte)pixel * weights[i];
                }

                output[x] = Pack(red >> WeightBits, green >> WeightBits, blue >> WeightBits);
            }
        }

        return result;
    }

    private const int WeightBits = 14;

    private const int Half = 1 << (WeightBits - 1);

    /// <summary>For each pixel of the result, the pixels of the source that make it. Their weights add up to 1.</summary>
    private static (int First, int[] Weights)[] Weigh(int sourceLength, double start, double length, int resultLength)
    {
        var step = length / resultLength;
        var reach = Math.Max(1, step);
        var result = new (int, int[])[resultLength];
        for (var i = 0; i < resultLength; i++)
        {
            var center = start + ((i + 0.5) * step) - 0.5;
            var first = Math.Clamp((int)Math.Ceiling(center - reach), 0, sourceLength - 1);
            var last = Math.Clamp((int)Math.Floor(center + reach), first, sourceLength - 1);
            var shares = new double[last - first + 1];
            for (var j = 0; j < shares.Length; j++)
            {
                shares[j] = Math.Max(0, 1 - (Math.Abs(first + j - center) / reach));
            }

            var total = shares.Sum();
            var weights = new int[shares.Length];
            var remaining = 1 << WeightBits;
            for (var j = 0; j < shares.Length; j++)
            {
                weights[j] = total > 0 ? (int)(shares[j] / total * (1 << WeightBits)) : 0;
                remaining -= weights[j];
            }

            // The rounding goes to the middle, where it does not show.
            weights[weights.Length / 2] += remaining;
            result[i] = (first, weights);
        }

        return result;
    }

    /// <summary>EXIF: how the camera was held.</summary>
    private static Orientation ReadOrientation(Bitmap bitmap)
    {
        const int orientation = 0x0112;
        if (!bitmap.PropertyIdList.Contains(orientation) || bitmap.GetPropertyItem(orientation)?.Value is not { Length: >= 2 } value)
        {
            return default;
        }

        return BitConverter.ToUInt16(value) switch
        {
            2 => new Orientation(0, true),
            3 => new Orientation(2, false),
            4 => new Orientation(2, true),
            5 => new Orientation(3, true),
            6 => new Orientation(1, false),
            7 => new Orientation(1, true),
            8 => new Orientation(3, false),
            _ => default,
        };
    }

    private static PixelImage Orient(int[] pixels, Size size, Orientation orientation)
    {
        if (orientation == default)
        {
            return new PixelImage(pixels, size);
        }

        var (width, height) = (size.Width, size.Height);
        var turned = orientation.Turns % 2 == 0 ? size : new Size(height, width);
        var result = new int[pixels.Length];
        for (var y = 0; y < turned.Height; y++)
        {
            for (var x = 0; x < turned.Width; x++)
            {
                var (sourceX, sourceY) = orientation.Turns switch
                {
                    1 => (y, height - 1 - x),
                    2 => (width - 1 - x, height - 1 - y),
                    3 => (width - 1 - y, x),
                    _ => (x, y),
                };
                sourceX = orientation.IsMirrored ? width - 1 - sourceX : sourceX;
                result[(y * turned.Width) + x] = pixels[(sourceY * width) + sourceX];
            }
        }

        return new PixelImage(result, turned);
    }
}
