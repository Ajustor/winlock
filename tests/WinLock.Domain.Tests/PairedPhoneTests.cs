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

    [Fact]
    public void EachUseHasItsOwnKey()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, "Pixel", out var phone, TestVectors.LockPublicKey));
        Assert.True(phone.CanLock);
        Assert.Equal(TestVectors.KeyId, phone.KeyId);
        Assert.Equal(TestVectors.LockKeyId, phone.LockKeyId);
        Assert.True(phone.Owns(TestVectors.KeyId));
        Assert.True(phone.Owns(TestVectors.LockKeyId));

        Assert.False(PairedPhone.TryCreate(TestVectors.PublicKey, "Pixel", out _, TestVectors.PublicKey));
    }

    [Fact]
    public void APhoneWithoutALockKeyDoesNotOwnAnEmptyIdentifier()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, "Pixel", out var phone));

        Assert.False(phone.CanLock);
        Assert.False(phone.Owns([]));
    }

    [Fact]
    public void LearningTheAddressChangesNothingElse()
    {
        var phone = TestVectors.Phone;
        Assert.Null(phone.Address);

        var located = phone.WithAddress(TestVectors.Address);

        Assert.Equal(TestVectors.Address, located.Address);
        Assert.Equal(phone.Name, located.Name);
        Assert.Equal(phone.PublicKey, located.PublicKey);
        Assert.Equal(phone.LockPublicKey, located.LockPublicKey);
    }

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
