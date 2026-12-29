using WinLock.App.Tray;
using WinLock.Application.Ports;
using WinLock.Domain;
using Xunit;

namespace WinLock.App.Tests;

public class PresenceChoiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARecognisedPhoneMakesTheChoiceAvailable(bool isEnabled) =>
        Assert.Equal(new PresenceChoice(true, isEnabled, null), Describe(isEnabled, new BluetoothAddress(1)));

    [Fact]
    public void WithoutARecognisedPhoneItSaysWhyAndIsNotChecked()
    {
        Assert.Equal(
            new PresenceChoice(false, false, "Déverrouillez une fois avec le téléphone pour l'activer."),
            Describe(isEnabled: true, address: null));
        Assert.Equal(
            new PresenceChoice(false, false, "Aucun téléphone n'est associé."),
            PresenceChoice.From(new PairingState(PcId.Create(), Phone: null)));
        Assert.False(PresenceChoice.From(null).IsAvailable);
        Assert.NotNull(PresenceChoice.From(null).Explanation);
    }

    private static PresenceChoice Describe(bool isEnabled, BluetoothAddress? address)
    {
        Assert.True(PairedPhone.TryCreate([1], "Pixel", out var phone, address: address));
        return PresenceChoice.From(new PairingState(PcId.Create(), phone, isEnabled));
    }
}
