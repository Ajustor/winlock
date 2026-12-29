using WinLock.App.Pairing;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;
using Xunit;

namespace WinLock.App.Tests.Pairing;

public class PairingTextTests
{
    [Theory]
    [InlineData("123456", "123 456")]
    [InlineData("000042", "000 042")]
    public void TheCodeIsSplitInTwo(string code, string expected) => Assert.Equal(expected, PairingText.Code(code));

    [Theory]
    [InlineData("Pixel 9", "Pixel 9")]
    [InlineData("  Téléphone   d'Alex ", "Téléphone d'Alex")]
    [InlineData("Te\u0301le\u0301phone", "Téléphone")]
    [InlineData("Tél 📱", "Tél 📱")]
    [InlineData("a\r\nb\tc", "a b c")]
    [InlineData("a\u2028b\u2029c\u0085d", "a b c d")]
    [InlineData("\u202Eabc\u202C\u200B\u2066", "abc")]
    [InlineData("a\u0336\u0335\u034F", "a")]
    [InlineData("\uD800abc\uDC00", "abc")]
    [InlineData("\u200B \u2060", "sans nom")]
    [InlineData("", "sans nom")]
    public void ThePhoneNameIsReducedToVisibleCharactersOnOneLine(string name, string expected) =>
        Assert.Equal(expected, PairingText.PhoneName(name));

    [Fact]
    public void ALongPhoneNameIsTruncated()
    {
        Assert.Equal(new string('a', 32), PairingText.PhoneName(new string('a', 32)));
        Assert.Equal(new string('a', 31) + "…", PairingText.PhoneName(new string('a', 64)));
        Assert.Equal(string.Concat(Enumerable.Repeat("📱", 32)), PairingText.PhoneName(string.Concat(Enumerable.Repeat("📱", 32))));
    }

    [Theory]
    [InlineData(120, "Temps restant : 2 min 0 s")]
    [InlineData(104.2, "Temps restant : 1 min 45 s")]
    [InlineData(59.9, "Temps restant : 1 min 0 s")]
    [InlineData(59, "Temps restant : 59 s")]
    [InlineData(0.1, "Temps restant : 1 s")]
    public void ShowsTheRemainingTime(double seconds, string expected) =>
        Assert.Equal(expected, PairingText.Remaining(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void EveryProblemHasATextAndListeningIsNotOne()
    {
        Assert.Null(PairingText.Problem(PhoneTransportState.Listening));
        Assert.All(
            Enum.GetValues<PhoneTransportState>().Where(state => state != PhoneTransportState.Listening),
            state => Assert.Contains("Paramètres", PairingText.Problem(state), StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyPairedIsAnnouncedAsASuccess() =>
        Assert.All(Enum.GetValues<PairingOutcome>(), outcome => Assert.Equal(
            outcome == PairingOutcome.Paired,
            PairingText.End(outcome).StartsWith("Téléphone associé.", StringComparison.Ordinal)));

    [Fact]
    public void TheTooltipFitsAndTellsWhetherAPhoneIsPaired()
    {
        Assert.Equal("WinLock : téléphone associé", Dialogs.TrayTooltip(isPhonePaired: true));
        Assert.Equal("WinLock : aucun téléphone associé", Dialogs.TrayTooltip(isPhonePaired: false));
    }
}
