using WinLock.Application.Appearance;
using WinLock.Application.Ports;
using Xunit;

namespace WinLock.Application.Tests.Appearance;

public class PictureHeaderTests
{
    private static readonly byte[] Png =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x0F, 0, 0, 0, 0x08, 0x70, 8, 2];

    // APP0, a DHT which is not a size, padding, then a progressive SOF: 2160 x 3840.
    private static readonly byte[] Jpeg =
        [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC4, 0, 3, 9, 0xFF, 0xFF, 0xC2, 0, 8, 8, 0x08, 0x70, 0x0F, 0, 3, 0xFF, 0xDA];

    [Fact]
    public void ReadsTheSize()
    {
        Assert.True(PictureHeader.TryRead(Png, out var header));
        Assert.Equal(new PictureHeader(PictureFormat.Png, 3840, 2160), header);

        Assert.True(PictureHeader.TryRead(Jpeg, out header));
        Assert.Equal(new PictureHeader(PictureFormat.Jpeg, 3840, 2160), header);
        Assert.Equal(3840 * 2160, header.Pixels);
    }

    [Fact]
    public void ATruncatedPictureHasNoSizeAndNeverThrows()
    {
        for (var length = 0; length < 24; length++)
        {
            Assert.False(PictureHeader.TryRead(Png.AsSpan(0, length), out _));
        }

        for (var length = 0; length < 23; length++)
        {
            Assert.False(PictureHeader.TryRead(Jpeg.AsSpan(0, length), out _));
        }
    }

    [Fact]
    public void RandomBytesNeverThrow()
    {
        var random = new Random(1);
        for (var i = 0; i < 20_000; i++)
        {
            var file = Jpeg.ToArray();
            file[random.Next(3, file.Length)] = (byte)random.Next(256);
            file[random.Next(3, file.Length)] = (byte)random.Next(256);
            _ = PictureHeader.TryRead(file, out _);
        }
    }

    [Fact]
    public void AnotherFormatIsRefused()
    {
        Assert.False(PictureHeader.TryRead("GIF89a\x10\0\x10\0"u8, out _));
        Assert.False(PictureHeader.TryRead("BM"u8, out _));
        Assert.False(PictureHeader.TryRead("<svg/>"u8, out _));
        Assert.False(PictureHeader.TryRead([.. Png[..16], 0, 0, 0, 0, 0, 0, 0, 1], out _));
        Assert.False(PictureHeader.TryRead([.. Png[..16], 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 1], out _));
    }

    [Fact]
    public void OnlyABoundedJpegCanBeKept()
    {
        byte[] end = [0xFF, 0xD9];
        Assert.True(SavedLockScreen.IsPicture([.. Jpeg, .. end]));
        Assert.False(SavedLockScreen.IsPicture([.. Png, .. end]));

        // Truncated: a decoder would fill the rest with grey, without any error.
        Assert.False(SavedLockScreen.IsPicture(Jpeg));

        byte[] tooWide = [.. Jpeg, .. end];
        tooWide[22] = 1;
        Assert.False(SavedLockScreen.IsPicture(tooWide));
        Assert.False(SavedLockScreen.IsPicture([.. Jpeg, .. new byte[SavedLockScreen.MaxPictureBytes], .. end]));
    }
}
