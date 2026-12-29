using WinLock.Application.Pairing;
using WinLock.Application.Protocol;
using WinLock.Application.Unlocking;
using WinLock.Domain;
using WinLock.Infrastructure.Cryptography;
using WinLock.Infrastructure.Storage;
using WinLock.Infrastructure.Tests.Storage;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests;

/// <summary>Use cases with the real cryptography and the real file, on the shared vectors.</summary>
public sealed class UnlockAndPairingTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly FakeTimeProvider _time = new();
    private readonly PairingWindow _window;
    private readonly UnlockUseCase _unlock;
    private readonly PairPhoneUseCase _pair;

    public UnlockAndPairingTests()
    {
        var path = Path.Combine(_directory.Path, "config.json");
        File.WriteAllText(path, $$"""{"pcId":"{{Convert.ToBase64String(TestVectors.PcIdBytes)}}","phone":null}""");
        var store = new JsonPairingStore(path);
        var verifier = new EcdsaSignatureVerifier();
        var limiter = new FailureLimiter(_time);
        _window = new PairingWindow(_time);
        _unlock = new UnlockUseCase(store, verifier, limiter);
        _pair = new PairPhoneUseCase(store, verifier, limiter, _window);
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task PairedPhoneUnlocks()
    {
        Assert.Equal(UnlockOutcome.NotPaired, Unlock(TestVectors.UnlockSignature));

        Assert.Equal(PairingOutcome.Paired, await Pair(TestVectors.PairSignature));

        Assert.Equal(UnlockOutcome.Accepted, Unlock(TestVectors.UnlockSignature));
    }

    [Fact]
    public async Task SignaturesAreNotInterchangeable()
    {
        Assert.Equal(PairingOutcome.InvalidSignature, await Pair(TestVectors.UnlockSignature));
        Assert.Equal(UnlockOutcome.NotPaired, Unlock(TestVectors.UnlockSignature));

        Assert.Equal(PairingOutcome.Paired, await Pair(TestVectors.PairSignature));

        Assert.Equal(UnlockOutcome.InvalidSignature, Unlock(TestVectors.PairSignature));
    }

    private UnlockOutcome Unlock(byte[] signature) =>
        _unlock.Execute(new UnlockMessage(TestVectors.KeyId, signature), NewNonce());

    private Task<PairingOutcome> Pair(byte[] signature)
    {
        _window.Open();
        return _pair.ExecuteAsync(
            new PairMessage(TestVectors.PublicKey, TestVectors.PhoneName, signature),
            NewNonce(),
            (code, _, _) => Task.FromResult(code == TestVectors.PairingCode),
            TestContext.Current.CancellationToken);
    }

    private Nonce NewNonce() => new(TestVectors.NonceBytes, _time);
}
