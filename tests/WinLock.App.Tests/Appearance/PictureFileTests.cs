using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using WinLock.App.Appearance;
using WinLock.App.Tests.Overlay;
using WinLock.Application.Appearance;
using WinLock.Application.Ports;
using Xunit;

namespace WinLock.App.Tests.Appearance;

public sealed class PictureFileTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    public static TheoryData<string> Formats => ["png", "jpeg"];

    [Theory]
    [MemberData(nameof(Formats))]
    public void KeepsAReducedJpegWithoutMetadata(string format)
    {
        using var bitmap = new Bitmap(5000, 1000, PixelFormat.Format24bppRgb);
        var item = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        var secret = "Paris 48.85"u8.ToArray();
        (item.Id, item.Type, item.Len, item.Value) = (0x010E, 2, secret.Length, secret);
        bitmap.SetPropertyItem(item);
        var original = Pictures.Save(bitmap, format == "png" ? ImageFormat.Png : ImageFormat.Jpeg);
        Assert.True(original.AsSpan().IndexOf(secret) >= 0);
        File.WriteAllBytes(_path, original);

        var (picture, problem) = PictureFile.Import(_path);

        Assert.Equal(PictureProblem.None, problem);
        Assert.True(SavedLockScreen.IsPicture(picture));
        Assert.True(PictureHeader.TryRead(picture, out var header));
        Assert.Equal(new PictureHeader(PictureFormat.Jpeg, 3840, 768), header);
        Assert.Equal(-1, picture.AsSpan().IndexOf(secret));
    }

    [Fact]
    public void TheContentDecidesNotTheName()
    {
        Assert.Equal((null, PictureProblem.NotJpegOrPng), PictureFile.Convert(Pictures.Create(4, 4, (_, _) => Color.Red, ImageFormat.Gif)));
        Assert.Equal((null, PictureProblem.NotJpegOrPng), PictureFile.Convert(Pictures.Create(4, 4, (_, _) => Color.Red, ImageFormat.Bmp)));
        Assert.Equal((null, PictureProblem.NotJpegOrPng), PictureFile.Convert([]));
    }

    [Fact]
    public void AFileThatAnnouncesTooManyPixelsIsNotDecoded()
    {
        var file = Pictures.Create(4, 4, (_, _) => Color.Red, ImageFormat.Png);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), 60_000);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(20), 60_000);

        Assert.Equal((null, PictureProblem.TooLarge), PictureFile.Convert(file));
    }

    [Fact]
    public void ADamagedPictureIsRefused()
    {
        var png = Pictures.Create(64, 64, (x, y) => Color.FromArgb(x, y, x ^ y), ImageFormat.Png);

        Assert.Equal((null, PictureProblem.Damaged), PictureFile.Convert(png[..40]));
        Assert.Equal((null, PictureProblem.Damaged), PictureFile.Convert(Pictures.Create(64, 64, (_, _) => Color.Red, ImageFormat.Jpeg)[..^500]));
    }

    [Fact]
    public void AMissingBusyOrHugeFileIsRefused()
    {
        Assert.Equal((null, PictureProblem.CannotRead), PictureFile.Import(_path + ".none"));
        Assert.Equal((null, PictureProblem.CannotRead), PictureFile.Import(Path.GetTempPath()));
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal((null, PictureProblem.CannotRead), PictureFile.Import(_path));
        }

        using (var file = File.OpenWrite(_path))
        {
            file.SetLength(PictureFile.MaxFileBytes + 1L);
        }

        Assert.Equal((null, PictureProblem.TooLarge), PictureFile.Import(_path));
    }

    [Fact]
    public void EveryProblemSaysWhatToDo() =>
        Assert.All(
            Enum.GetValues<PictureProblem>().Where(problem => problem != PictureProblem.None),
            problem => Assert.EndsWith(".", AppearanceText.Describe(problem), StringComparison.Ordinal));
}
