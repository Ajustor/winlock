using System.Buffers.Binary;

namespace WinLock.Application.Appearance;

public enum PictureFormat
{
    Jpeg,
    Png,
}

/// <summary>
/// Format and size of a picture, read from its first bytes. Checked before the picture is handed to a
/// decoder: a small file can announce billions of pixels.
/// </summary>
public readonly record struct PictureHeader(PictureFormat Format, int Width, int Height)
{
    private static ReadOnlySpan<byte> PngStart => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];

    public long Pixels => (long)Width * Height;

    /// <summary>Only JPEG and PNG, whatever the name of the file. Never throws.</summary>
    public static bool TryRead(ReadOnlySpan<byte> file, out PictureHeader header)
    {
        header = file.StartsWith(PngStart) ? ReadPng(file) : ReadJpeg(file);
        return header is { Width: > 0, Height: > 0 };
    }

    private static PictureHeader ReadPng(ReadOnlySpan<byte> file)
    {
        var size = file[PngStart.Length..];
        return size.Length < 8
            ? default
            : new PictureHeader(
                PictureFormat.Png, BinaryPrimitives.ReadInt32BigEndian(size), BinaryPrimitives.ReadInt32BigEndian(size[4..]));
    }

    /// <summary>Goes from segment to segment until the one that starts the picture (SOF).</summary>
    private static PictureHeader ReadJpeg(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return default;
        }

        var rest = file[2..];
        while (rest.Length >= 4 && rest[0] == 0xFF)
        {
            var marker = rest[1];
            if (marker == 0xFF)
            {
                // Padding.
                rest = rest[1..];
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (marker is < 0xC0 or (>= 0xD0 and <= 0xDA) || length < 2 || rest.Length < length + 2)
            {
                // The data started, or the file is damaged, before any size.
                return default;
            }

            if (marker is <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return length < 7
                    ? default
                    : new PictureHeader(
                        PictureFormat.Jpeg,
                        BinaryPrimitives.ReadUInt16BigEndian(rest[7..]),
                        BinaryPrimitives.ReadUInt16BigEndian(rest[5..]));
            }

            rest = rest[(length + 2)..];
        }

        return default;
    }
}
