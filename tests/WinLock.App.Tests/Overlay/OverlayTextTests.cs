using WinLock.App.Overlay;
using WinLock.Domain;
using Xunit;

namespace WinLock.App.Tests.Overlay;

public class OverlayTextTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 9, 5, 0);
    private static readonly OverlayLine Emergency = new(OverlayLineKind.Notice, "Secours : Ctrl+Alt+Suppr, puis votre PIN Windows.");

    [Fact]
    public void ShowsTheTextOfTheSpec() =>
        Assert.Equal(
            [
                new OverlayLine(OverlayLineKind.Time, "09:05"),
                new OverlayLine(OverlayLineKind.Message, "Verrouillé. Déverrouillez avec votre téléphone."),
                Emergency,
            ],
            OverlayText.Create(LockScreenSettings.Black, Now, releaseIn: null));

    [Fact]
    public void ShowsTheDateInFrench() =>
        Assert.Contains(
            new OverlayLine(OverlayLineKind.Date, "mercredi 30 décembre"),
            OverlayText.Create(LockScreenSettings.Photo, Now, releaseIn: null));

    [Fact]
    public void WithoutAMessageItOnlySaysThatThePcIsLocked() =>
        Assert.Equal(
            [new OverlayLine(OverlayLineKind.Message, "Verrouillé."), Emergency],
            OverlayText.Create(LockScreenSettings.Discreet, Now, releaseIn: null));

    [Fact]
    public void ShowsACountdownOnlyWithTheAutomaticRelease()
    {
        var lines = OverlayText.Create(LockScreenSettings.Black, Now, releaseIn: 42);

        Assert.Equal(OverlayText.Create(LockScreenSettings.Black, Now, releaseIn: null), lines[..^1]);
        Assert.Equal(new OverlayLine(OverlayLineKind.Notice, "Développement : libération automatique dans 42 s."), lines[^1]);
    }

    [Fact]
    public void MovesAFewPixelsEveryMinute()
    {
        for (var minute = 0; minute < 60; minute++)
        {
            var shift = OverlayText.Shift(Now.AddMinutes(minute));
            Assert.InRange(shift, -OverlayText.MaxShift, OverlayText.MaxShift);
            Assert.NotEqual(shift, OverlayText.Shift(Now.AddMinutes(minute + 1)));
        }
    }
}
