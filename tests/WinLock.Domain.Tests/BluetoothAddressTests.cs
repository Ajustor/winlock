using Xunit;

namespace WinLock.Domain.Tests;

public class BluetoothAddressTests
{
    [Theory]
    [InlineData(1UL, "000000000001")]
    [InlineData(0xA1B2C3D4E5F6UL, "A1B2C3D4E5F6")]
    [InlineData(0xFFFFFFFFFFFFUL, "FFFFFFFFFFFF")]
    public void IsReadBackAsWritten(ulong value, string expected)
    {
        var address = new BluetoothAddress(value);

        Assert.Equal(expected, address.ToHex());
        Assert.True(BluetoothAddress.TryParse(expected, out var parsed));
        Assert.True(address == parsed);
        Assert.Equal(value, parsed.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("000000000000")]
    [InlineData("A1B2C3D4E5F")]
    [InlineData("A1B2C3D4E5F60")]
    [InlineData("A1:B2:C3:D4:")]
    [InlineData(" 1B2C3D4E5F6")]
    [InlineData("0x1B2C3D4E5F")]
    public void AnythingElseIsRefused(string text) => Assert.False(BluetoothAddress.TryParse(text, out _));

    [Theory]
    [InlineData(0UL)]
    [InlineData(0x1000000000000UL)]
    public void OnlyFortyEightBitsAreAccepted(ulong value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new BluetoothAddress(value));

    [Fact]
    public void ItsTextDoesNotRevealIt() =>
        Assert.Equal("BluetoothAddress", $"{new BluetoothAddress(0xA1B2C3D4E5F6)}");
}
