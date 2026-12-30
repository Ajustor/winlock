using System.Drawing;
using System.Drawing.Imaging;
using WinLock.App.Overlay;
using WinLock.Domain;
using Xunit;

namespace WinLock.App.Tests.Overlay;

public class BackdropTests
{
    private static readonly Size Monitor = new(640, 360);
    private static readonly DateTime Now = new(2026, 12, 30, 14, 32, 0);

    [Fact]
    public void AReadableColourIsUsedForEverything()
    {
        using var backdrop = Backdrop.Plain(LockScreenSettings.Note);

        Assert.True(backdrop.IsReadable);
        Assert.Equal(
            (LockScreenSettings.Note.TextColor, LockScreenSettings.Note.TextColor, false),
            (backdrop.TextColor, backdrop.NoticeColor, backdrop.HasPlate));
    }

    [Theory]
    [InlineData("#FFFFFF", "#F2E3C6", "#000000")]
    [InlineData("#000000", "#000000", "#FFFFFF")]
    [InlineData("#777777", "#777777", null)]
    [InlineData("#FF0000", "#FF0000", null)]
    public void TheEmergencyLineCanBeReadWhateverTheColours(string back, string text, string? expected)
    {
        Assert.True(Rgb.TryParse(back, out var backColor));
        Assert.True(Rgb.TryParse(text, out var textColor));

        using var backdrop = Backdrop.Plain(LockScreenSettings.Black with { BackColor = backColor, TextColor = textColor });

        Assert.False(backdrop.IsReadable);
        Assert.Equal(textColor, backdrop.TextColor);
        Assert.False(backdrop.HasPlate);
        Assert.True(backdrop.NoticeColor.IsReadableOn(backColor));
        Assert.Equal(expected ?? $"{backdrop.NoticeColor}", $"{backdrop.NoticeColor}");
    }

    [Fact]
    public void WithoutItsPictureTheBackgroundIsBlackAndTheTextReadable()
    {
        using var backdrop = Backdrop.Plain(LockScreenSettings.Photo with { BackColor = Rgb.White, TextColor = Rgb.Black });

        Assert.Equal((Rgb.Black, null), (backdrop.Color, backdrop.Picture));
        Assert.True(backdrop.TextColor.IsReadableOn(Rgb.Black));
        Assert.True(backdrop.NoticeColor.IsReadableOn(Rgb.Black));
    }

    [Fact]
    public void ThePixelsBehindTheTextDecide()
    {
        // White, except at the bottom left where the text of this model is.
        var source = Pictures.Decode(Pictures.Create(
            64, 36, (x, y) => x < 36 && y > 12 ? Color.Black : Color.White, ImageFormat.Png));
        var settings = LockScreenSettings.Photo with { Darkening = 0 };

        using var atTheBottom = Create(settings, source, new Size(1280, 720));
        using var atTheTop = Create(settings with { Position = TextPosition.TopRight }, source, new Size(1280, 720));

        Assert.True(atTheBottom.IsReadable);
        Assert.False(atTheTop.IsReadable);
        Assert.Equal((Rgb.Black, false), (atTheTop.NoticeColor, atTheTop.HasPlate));
    }

    [Fact]
    public void TheDarkenedPicturesAreMeasured()
    {
        var source = Pictures.Plain(Color.FromArgb(0xB0, 0xB0, 0xB0));

        using var clear = Create(LockScreenSettings.Photo with { Darkening = 0 }, source);
        using var dark = Create(LockScreenSettings.Photo with { Darkening = 60 }, source);

        Assert.False(clear.IsReadable);
        Assert.True(dark.IsReadable);
    }

    [Fact]
    public void ABackgroundWhereNoColourWorksGetsAPlateUnderTheEmergencyLine()
    {
        var source = Pictures.Decode(Pictures.Create(
            96, 54, (x, y) => (x + y) % 2 == 0 ? Color.Black : Color.White, ImageFormat.Png));

        using var backdrop = Create(LockScreenSettings.Photo with { Darkening = 0, TextColor = new Rgb(0x20, 0x20, 0x20) }, source);

        Assert.False(backdrop.IsReadable);
        Assert.Equal((Rgb.White, true), (backdrop.NoticeColor, backdrop.HasPlate));

        // On the line itself, only the plate and the letters: nothing of the picture.
        using var screen = Paint(backdrop, 1);
        var line = FindNotice(backdrop.Settings);
        var middle = Enumerable.Range((int)line.Left, (int)line.Width).Count(x => screen.GetPixel(x, (int)line.Top + 2).GetBrightness() < 0.1f);
        Assert.Equal((int)line.Width, middle);
    }

    [Fact]
    public void ThePreviewIsAReductionOfTheScreen()
    {
        var source = Pictures.Decode(Pictures.Create(64, 36, (x, y) => Color.FromArgb(x * 3, y * 6, 90), ImageFormat.Png));
        var monitor = new Size(1920, 1080);
        var reduced = new Size(960, 540);
        foreach (var settings in new[] { LockScreenSettings.Black, LockScreenSettings.Note, LockScreenSettings.Photo })
        {
            using var screenBackdrop = Create(settings, source, monitor, monitor);
            using var previewBackdrop = Create(settings, source, monitor, reduced);
            using var screen = Paint(screenBackdrop, 1, monitor);
            using var preview = Paint(previewBackdrop, 0.5f, monitor);
            using var expected = new Bitmap(screen, reduced);

            Assert.Equal(screenBackdrop.IsReadable, previewBackdrop.IsReadable);
            Assert.InRange(Difference(expected, preview), 0, 1.5);
        }
    }

    [Fact]
    public void TheTextMovesWithTheMinuteButTheBackgroundDoesNot()
    {
        using var backdrop = Create(LockScreenSettings.Photo, Pictures.Plain(Color.SteelBlue));
        using var first = Paint(backdrop, 1);
        using var second = Paint(backdrop, 1, time: Now.AddMinutes(1));

        Assert.True(Difference(first, second) > 0);
        Assert.Equal(first.GetPixel(639, 0), second.GetPixel(639, 0));
        Assert.Equal(first.GetPixel(0, 359), second.GetPixel(0, 359));
    }

    private static Backdrop Create(LockScreenSettings settings, PixelImage source, Size? monitor = null, Size? display = null)
    {
        var size = monitor ?? Monitor;
        return settings.Background == LockScreenBackground.Color
            ? Backdrop.Plain(settings)
            : Backdrop.WithPicture(
                settings, source.Cover(display ?? size), Backdrop.CreateSample(source, size), size, 96, hasCountdown: false);
    }

    private static Bitmap Paint(Backdrop backdrop, float scale, Size? monitor = null, DateTime? time = null)
    {
        var size = monitor ?? Monitor;
        var bitmap = new Bitmap((int)(size.Width * scale), (int)(size.Height * scale));
        using var graphics = Graphics.FromImage(bitmap);
        graphics.ScaleTransform(scale, scale);
        OverlayPainter.Paint(graphics, backdrop, size, 96, time ?? Now, releaseIn: null);
        return bitmap;
    }

    private static RectangleF FindNotice(LockScreenSettings settings)
    {
        using var surface = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(surface);
        var box = OverlayLayout.Place(graphics, settings, OverlayText.Create(settings, Now, releaseIn: null), Monitor, 96)[^1].Box;
        box.Offset(OverlayText.Shift(Now), OverlayText.Shift(Now));
        return box;
    }

    /// <summary>Average on every channel, out of 255.</summary>
    private static double Difference(Bitmap one, Bitmap other)
    {
        Assert.Equal(one.Size, other.Size);
        var total = 0L;
        for (var y = 0; y < one.Height; y += 3)
        {
            for (var x = 0; x < one.Width; x += 3)
            {
                var (a, b) = (one.GetPixel(x, y), other.GetPixel(x, y));
                total += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            }
        }

        return total / (one.Width * one.Height / 9.0 * 3);
    }
}
