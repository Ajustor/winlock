using Xunit;

namespace WinLock.Domain.Tests;

public class RgbTests
{
    [Fact]
    public void ReadsWhatItWrites()
    {
        var color = new Rgb(0x12, 0x34, 0xAB);

        Assert.Equal("#1234AB", color.ToString());
        Assert.True(Rgb.TryParse("#1234AB", out var same) && same == color);
        Assert.True(Rgb.TryParse("#1234ab", out same) && same == color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234AB")]
    [InlineData("#1234A")]
    [InlineData("#1234ABC")]
    [InlineData("#12 4AB")]
    [InlineData("#+234AB")]
    [InlineData("#1234AG")]
    [InlineData("red")]
    public void RefusesAnythingElse(string? text) => Assert.False(Rgb.TryParse(text, out _));

    [Fact]
    public void MeasuresTheContrastOfWcag()
    {
        Assert.Equal(21, Rgb.Contrast(Rgb.White.Luminance, Rgb.Black.Luminance), 3);
        Assert.Equal(1, Rgb.Contrast(Rgb.White.Luminance, Rgb.White.Luminance), 3);

        // The two greys around the limit on white, as published by WCAG checkers.
        Assert.True(new Rgb(0x76, 0x76, 0x76).IsReadableOn(Rgb.White));
        Assert.False(new Rgb(0x77, 0x77, 0x77).IsReadableOn(Rgb.White));
    }

    [Fact]
    public void BlackOrWhiteCanBeReadOnAnyGrey()
    {
        for (var value = 0; value < 256; value++)
        {
            var grey = new Rgb((byte)value, (byte)value, (byte)value);
            Assert.True(Rgb.White.IsReadableOn(grey) || Rgb.Black.IsReadableOn(grey));
        }
    }
}
