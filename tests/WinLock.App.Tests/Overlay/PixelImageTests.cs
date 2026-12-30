using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using WinLock.App.Overlay;
using Xunit;

namespace WinLock.App.Tests.Overlay;

public class PixelImageTests
{
    [Fact]
    public void KeepsThePixelsOfAPictureThatIsSmallEnough()
    {
        var picture = Pictures.Decode(Pictures.Create(3, 2, (x, y) => Color.FromArgb(x * 100, y * 200, 7), ImageFormat.Png));

        Assert.Equal(new Size(3, 2), picture.Size);
        Assert.Equal(unchecked((int)0xFFC8C807), picture[2, 1]);
    }

    [Fact]
    public void ReducesToTheLargestSideAndKeepsTheAverage()
    {
        // Black and white columns.
        var picture = Pictures.Decode(
            Pictures.Create(400, 200, (x, _) => x % 2 == 0 ? Color.Black : Color.White, ImageFormat.Png), maxSide: 50);

        Assert.Equal(new Size(50, 25), picture.Size);
        Assert.InRange(picture[25, 12] & 0xFF, 120, 135);
    }

    [Fact]
    public void WhatIsTransparentBecomesBlack()
    {
        var picture = Pictures.Decode(
            Pictures.Create(2, 1, (x, _) => Color.FromArgb(x == 0 ? 0 : 128, Color.White), ImageFormat.Png));

        Assert.Equal(unchecked((int)0xFF000000), picture[0, 0]);
        Assert.InRange(picture[1, 0] & 0xFF, 127, 129);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(16, 9)]
    [InlineData(7, 300)]
    public void CoversAnySizeFromTheMiddle(int width, int height)
    {
        // Red in the middle, blue on the edges.
        var source = Pictures.Decode(Pictures.Create(
            90, 90, (x, y) => x is >= 30 and < 60 && y is >= 30 and < 60 ? Color.Red : Color.Blue, ImageFormat.Png));

        var picture = source.Cover(new Size(width, height));

        Assert.Equal(new Size(width, height), picture.Size);
        Assert.Equal(unchecked((int)0xFFFF0000), picture[width / 2, height / 2]);
    }

    [Fact]
    public void DarkensLikeABlackVeil()
    {
        using var bitmap = Pictures.Plain(Color.FromArgb(200, 100, 0)).ToBitmap(darkening: 45);

        Assert.Equal(Color.FromArgb(110, 55, 0).ToArgb(), bitmap.GetPixel(3, 3).ToArgb());
        Assert.Equal(255, PixelImage.DarkeningTable(0)[255]);
        Assert.Equal(51, PixelImage.DarkeningTable(80)[255]);
    }

    // 4 x 2 squares of 16 pixels, a red one at the top left once upright.
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 3, 0)]
    [InlineData(3, 3, 1)]
    [InlineData(4, 0, 1)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 0, 1)]
    [InlineData(7, 3, 1)]
    [InlineData(8, 3, 0)]
    public void HonoursTheOrientationOfTheCamera(short orientation, int storedX, int storedY)
    {
        using var bitmap = new Bitmap(64, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Black);
            graphics.FillRectangle(Brushes.Red, storedX * 16, storedY * 16, 16, 16);
        }

        var item = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        (item.Id, item.Type, item.Len, item.Value) = (0x0112, 3, 2, BitConverter.GetBytes(orientation));
        bitmap.SetPropertyItem(item);

        var picture = Pictures.Decode(Pictures.Save(bitmap, ImageFormat.Jpeg));

        Assert.Equal(orientation >= 5 ? new Size(32, 64) : new Size(64, 32), picture.Size);
        Assert.True(Color.FromArgb(picture[8, 8]).R > 200);
    }
}
