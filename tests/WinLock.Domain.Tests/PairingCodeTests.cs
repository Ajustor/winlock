using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class PairingCodeTests
{
    [Fact]
    public void MatchesTheSharedVectors()
    {
        Assert.NotEmpty(TestVectors.PairingCodes);
        Assert.All(TestVectors.PairingCodes, item => Assert.Equal(
            item.Code,
            PairingCode.Derive(
                TestVectors.PublicKey,
                TestVectors.LockPublicKey,
                TestVectors.PcId,
                new Nonce(item.Nonce, new FakeTimeProvider()))));
    }
}
