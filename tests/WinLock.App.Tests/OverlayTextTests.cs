using System.Drawing;
using WinLock.App.Overlay;
using Xunit;

namespace WinLock.App.Tests;

public class OverlayTextTests
{
    private static readonly DateTime Now = new(2026, 12, 29, 9, 5, 0);

    [Fact]
    public void ShowsTheTextOfTheSpec()
    {
        Assert.Equal(
            [
                new OverlayLine("09:05", 48),
                new OverlayLine("Verrouillé. Déverrouillez avec votre téléphone.", 14),
                new OverlayLine("Secours : Ctrl+Alt+Suppr, puis votre PIN Windows.", 11),
            ],
            OverlayText.Create(Now, releaseIn: null));
        Assert.Equal("Segoe UI", OverlayText.FontName);
        Assert.Equal(Color.FromArgb(0x5A, 0x5A, 0x5A), OverlayText.Color);
    }

    [Fact]
    public void ShowsACountdownOnlyWithTheAutomaticRelease()
    {
        var lines = OverlayText.Create(Now, releaseIn: 42);

        Assert.Equal(OverlayText.Create(Now, releaseIn: null), lines[..^1]);
        Assert.Equal("Développement : libération automatique dans 42 s.", lines[^1].Text);
    }

    [Fact]
    public void MovesAFewPixelsEveryMinute()
    {
        for (var minute = 0; minute < 60; minute++)
        {
            var shift = OverlayText.Shift(Now.AddMinutes(minute));
            Assert.InRange(shift, -8, 8);
            Assert.NotEqual(shift, OverlayText.Shift(Now.AddMinutes(minute + 1)));
        }
    }
}
