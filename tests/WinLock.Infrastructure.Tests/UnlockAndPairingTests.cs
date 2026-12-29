using System.Security.Cryptography;
using WinLock.Application.Locking;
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
    private readonly PhoneLockUseCase _lock;
    private readonly PairPhoneUseCase _pair;
    private readonly JsonPairingStore _store;

    public UnlockAndPairingTests()
    {
        var path = Path.Combine(_directory.Path, "config.json");
        File.WriteAllText(path, $$"""{"pcId":"{{Convert.ToBase64String(TestVectors.PcIdBytes)}}","phone":null}""");
        _store = new JsonPairingStore(path);
        var verifier = new EcdsaSignatureVerifier();
        var limiter = new FailureLimiter(_time);
        _window = new PairingWindow(_time);
        _unlock = new UnlockUseCase(_store, verifier, limiter);
        _lock = new PhoneLockUseCase(_store, verifier);
        _pair = new PairPhoneUseCase(_store, verifier, limiter, _window);
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task PairedPhoneUnlocks()
    {
        Assert.Equal(UnlockOutcome.NotPaired, Unlock(TestVectors.UnlockSignature));

        Assert.Equal(PairingOutcome.Paired, await Pair(TestVectors.PairSignature));

        Assert.Equal(UnlockOutcome.Accepted, Unlock(TestVectors.UnlockSignature));
        Assert.Equal(PhoneLockOutcome.Accepted, Lock(TestVectors.LockKeyId, TestVectors.LockSignature));
    }

    [Fact]
    public async Task TheLockKeyNeverUnlocksAndTheUnlockKeyNeverLocks()
    {
        await Pair(TestVectors.PairSignature);
        byte[][] signatures = [TestVectors.UnlockSignature, TestVectors.LockSignature, TestVectors.PairSignature];

        foreach (var signature in signatures)
        {
            Assert.Equal(
                UnlockOutcome.UnknownKey,
                _unlock.Execute(new UnlockMessage(TestVectors.LockKeyId, signature), NewNonce()));
            Assert.Equal(PhoneLockOutcome.UnknownKey, Lock(TestVectors.KeyId, signature));
        }

        // Even under the right identifier, the signature is checked with the key of that use only.
        Assert.Equal(UnlockOutcome.InvalidSignature, Unlock(TestVectors.LockSignature));
        Assert.Equal(PhoneLockOutcome.InvalidSignature, Lock(TestVectors.LockKeyId, TestVectors.UnlockSignature));
    }

    [Fact]
    public async Task APointThatIsNotOnTheCurveIsNotStoredAsALockKey()
    {
        // Of the right length and form: only the real check sees it.
        var invalid = TestVectors.LockPublicKey;
        invalid[^1] ^= 1;
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(TestVectors.PrivateKey, out _);
        var signature = key.SignData(
            SignedPayload.ForPairing(invalid, TestVectors.PcId, NewNonce()),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);

        Assert.Equal(PairingOutcome.InvalidSignature, await Pair(signature, invalid));
        Assert.Null(_store.Load().Phone);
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

    private PhoneLockOutcome Lock(byte[] keyId, byte[] signature) =>
        _lock.Execute(new LockMessage(keyId, signature), NewNonce());

    private Task<PairingOutcome> Pair(byte[] signature, byte[]? lockPublicKey = null)
    {
        _window.Open();
        return _pair.ExecuteAsync(
            new PairMessage(
                TestVectors.PublicKey, lockPublicKey ?? TestVectors.LockPublicKey, TestVectors.PhoneName, signature),
            NewNonce(),
            TestVectors.Address,
            (code, _, _) => Task.FromResult(code == TestVectors.PairingCode),
            TestContext.Current.CancellationToken);
    }

    private Nonce NewNonce() => new(TestVectors.NonceBytes, _time);
}
