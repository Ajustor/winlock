using Xunit;

namespace WinLock.Domain.Tests;

public class LockScreenSettingsTests
{
    [Fact]
    public void TheModelsAreThoseOfTheSpec()
    {
        var black = LockScreenSettings.Black;
        Assert.Equal(
            (LockScreenBackground.Color, "#000000", 45, "#8A8A8A", true, false, ClockSize.Medium, TextPosition.MiddleCenter, OtherMonitors.Black),
            (black.Background, $"{black.BackColor}", black.Darkening, $"{black.TextColor}", black.ShowsTime, black.ShowsDate, black.ClockSize, black.Position, black.OtherMonitors));
        Assert.Equal("Verrouillé. Déverrouillez avec votre téléphone.", black.Message);

        Assert.Equal(
            black with
            {
                Background = LockScreenBackground.Picture,
                TextColor = Rgb.White,
                ShowsDate = true,
                ClockSize = ClockSize.Large,
                Position = TextPosition.BottomLeft,
                OtherMonitors = OtherMonitors.SameBackground,
            },
            LockScreenSettings.Photo);
        Assert.Equal(
            ("#12343B", "#F2E3C6", ClockSize.Large, TextPosition.MiddleLeft, OtherMonitors.SameBackground),
            ($"{LockScreenSettings.Note.BackColor}", $"{LockScreenSettings.Note.TextColor}", LockScreenSettings.Note.ClockSize, LockScreenSettings.Note.Position, LockScreenSettings.Note.OtherMonitors));
        Assert.Equal(
            black with { TextColor = new Rgb(0x7D, 0x7D, 0x7D), Message = "", ShowsTime = false, Position = TextPosition.BottomRight },
            LockScreenSettings.Discreet);
    }

    [Fact]
    public void TheModelsAreValidAndReadableOnTheirColour() =>
        Assert.All(
            [LockScreenSettings.Black, LockScreenSettings.Photo, LockScreenSettings.Note, LockScreenSettings.Discreet],
            model => Assert.True(model.IsValid && model.TextColor.IsReadableOn(model.BackColor)));

    public static TheoryData<LockScreenSettings> Invalid =>
    [
        new LockScreenSettings { Background = (LockScreenBackground)2 },
        new LockScreenSettings { ClockSize = (ClockSize)(-1) },
        new LockScreenSettings { Position = (TextPosition)9 },
        new LockScreenSettings { OtherMonitors = (OtherMonitors)2 },
        new LockScreenSettings { Darkening = -5 },
        new LockScreenSettings { Darkening = 85 },
        new LockScreenSettings { Darkening = 42 },
        new LockScreenSettings { Message = null! },
        new LockScreenSettings { Message = new string('a', 121) },
        new LockScreenSettings { Message = "a\nb\nc\nd\ne" },
        new LockScreenSettings { Message = "a\r\nb" },
        new LockScreenSettings { Message = "\uD83D" },
        new LockScreenSettings { Message = " a" },
    ];

    [Theory]
    [MemberData(nameof(Invalid))]
    public void EveryValueIsChecked(LockScreenSettings settings) => Assert.False(settings.IsValid);
}
