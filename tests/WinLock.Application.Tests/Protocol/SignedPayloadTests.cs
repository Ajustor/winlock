using WinLock.Application.Protocol;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Protocol;

public class SignedPayloadTests
{
    private readonly Nonce _nonce = new(TestVectors.NonceBytes, new FakeTimeProvider());

    [Fact]
    public void UnlockPayloadMatchesTheVector() =>
        Assert.Equal(TestVectors.UnlockPayload, SignedPayload.ForUnlock(TestVectors.PcId, _nonce));

    [Fact]
    public void PairPayloadMatchesTheVector() =>
        Assert.Equal(
            TestVectors.PairPayload, SignedPayload.ForPairing(TestVectors.LockPublicKey, TestVectors.PcId, _nonce));

    [Fact]
    public void LockPayloadMatchesTheVector() =>
        Assert.Equal(TestVectors.LockPayload, SignedPayload.ForLock(TestVectors.PcId, _nonce));
}
