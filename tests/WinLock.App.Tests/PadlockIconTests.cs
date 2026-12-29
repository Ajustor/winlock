using System.Drawing;
using WinLock.App.Tray;
using Xunit;

namespace WinLock.App.Tests;

public class PadlockIconTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    public void HasALightBodyAndADarkOutline(int size)
    {
        using var bitmap = PadlockIcon.Draw(size);

        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.True(bitmap.GetPixel(size / 4, size * 3 / 4).GetBrightness() > 0.9);
        var outline = bitmap.GetPixel(size / 2, (size * 31 / 32));
        Assert.True(outline is { A: > 200 } && outline.GetBrightness() < 0.2);
    }

    [Fact]
    public void IconIsUsable()
    {
        using var icon = new PadlockIcon(16);

        Assert.Equal(new Size(16, 16), icon.Icon.Size);
    }
}
