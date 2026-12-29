using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class PairedPhoneTests
{
    [Fact]
    public void KeyIdMatchesTheSharedVector()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, "Pixel", out var phone));
        Assert.Equal(TestVectors.KeyId, phone.KeyId);
    }

    [Fact]
    public void EmptyKeyIsRefused() => Assert.False(PairedPhone.TryCreate([], "Pixel", out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\nb")]
    [InlineData("a\0")]
    public void UnusableNameIsRefused(string? name) =>
        Assert.False(PairedPhone.TryCreate(TestVectors.PublicKey, name, out _));

    [Fact]
    public void NameIsLimitedTo64Characters()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, new string('a', 64), out _));
        Assert.False(PairedPhone.TryCreate(TestVectors.PublicKey, new string('a', 65), out _));
    }
}
