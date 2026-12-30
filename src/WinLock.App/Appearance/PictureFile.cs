using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WinLock.App.Overlay;
using WinLock.Application.Appearance;
using WinLock.Application.Ports;

namespace WinLock.App.Appearance;

internal enum PictureProblem
{
    None,
    CannotRead,
    NotJpegOrPng,
    TooLarge,
    Damaged,
}

/// <summary>
/// Turns the picture chosen by the user into the one that WinLock keeps: reduced, upright, without
/// transparency nor metadata.
/// </summary>
internal static class PictureFile
{
    public const int MaxFileBytes = 60 * 1024 * 1024;

    /// <summary>Above the 64 megapixels of the usual phones. Decoding needs up to 8 bytes for each pixel.</summary>
    public const long MaxPixels = 70_000_000;

    /// <summary>Slow, but does not hold the painting of the black windows. Never throws.</summary>
    /// <param name="path">Chosen by the user, never kept nor logged.</param>
    public static (byte[]? Picture, PictureProblem Problem) Import(string path)
    {
        byte[] file;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxFileBytes)
            {
                return (null, PictureProblem.TooLarge);
            }

            file = new byte[stream.Length];
            stream.ReadExactly(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, PictureProblem.CannotRead);
        }

        return Convert(file);
    }

    internal static (byte[]? Picture, PictureProblem Problem) Convert(byte[] file)
    {
        if (!PictureHeader.TryRead(file, out var header))
        {
            return (null, PictureProblem.NotJpegOrPng);
        }

        if (header.Pixels > MaxPixels)
        {
            return (null, PictureProblem.TooLarge);
        }

        try
        {
            var pixels = PixelImage.Decode(file, header, SavedLockScreen.MaxPictureSide);
            using var bitmap = pixels.ToBitmap(darkening: 0);
            foreach (var quality in (long[])[90, 60])
            {
                var picture = Encode(bitmap, quality);
                if (SavedLockScreen.IsPicture(picture))
                {
                    return (picture, PictureProblem.None);
                }
            }

            return (null, PictureProblem.TooLarge);
        }
        catch (Exception exception) when (exception is ArgumentException or ExternalException or OutOfMemoryException or InvalidOperationException)
        {
            // GDI+ has no other way to say that the content makes no sense.
            return (null, PictureProblem.Damaged);
        }
    }

    private static byte[] Encode(Bitmap bitmap, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().Single(encoder => encoder.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        using var stream = new MemoryStream();
        bitmap.Save(stream, codec, parameters);
        return stream.ToArray();
    }
}
