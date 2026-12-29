using WinLock.Application.Locking;
using WinLock.Application.Protocol;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Locking;

public class PhoneLockUseCaseTests
{
    private static readonly LockMessage Valid = new(TestVectors.LockKeyId, TestVectors.LockSignature);

    private readonly FakeTimeProvider _time = new();
    private readonly FakePairingStore _store = new() { Phone = TestVectors.Phone };
    private readonly FakeSignatureVerifier _verifier =
        new(TestVectors.LockPublicKey, TestVectors.LockPayload, TestVectors.LockSignature);
    private readonly PhoneLockUseCase _useCase;

    public PhoneLockUseCaseTests() => _useCase = new PhoneLockUseCase(_store, _verifier);

    [Fact]
    public void ValidSignatureIsAcceptedOnce()
    {
        var nonce = NewNonce();

        Assert.Equal(PhoneLockOutcome.Accepted, _useCase.Execute(Valid, nonce));
        Assert.Equal(PhoneLockOutcome.NonceUsed, _useCase.Execute(Valid, nonce));
        Assert.Equal(1, _verifier.Calls);
    }

    [Fact]
    public void ExpiredNonceIsRefused()
    {
        var nonce = NewNonce();
        _time.Advance(Nonce.Validity);

        Assert.Equal(PhoneLockOutcome.NonceExpired, _useCase.Execute(Valid, nonce));
    }

    [Fact]
    public void SignatureOfAnotherConnectionIsRefusedAndConsumesTheNonce()
    {
        var nonce = Nonce.Create(_time);

        Assert.Equal(PhoneLockOutcome.InvalidSignature, _useCase.Execute(Valid, nonce));
        Assert.Equal(PhoneLockOutcome.NonceUsed, _useCase.Execute(Valid, nonce));
    }

    [Fact]
    public void WithoutPairedPhoneNothingIsAccepted()
    {
        _store.Phone = null;

        Assert.Equal(PhoneLockOutcome.NotPaired, _useCase.Execute(Valid, NewNonce()));
    }

    [Fact]
    public void AnyOtherKeyIdIsUnknown()
    {
        Assert.Equal(PhoneLockOutcome.UnknownKey, _useCase.Execute(Valid with { KeyId = TestVectors.KeyId }, NewNonce()));
        Assert.Equal(PhoneLockOutcome.UnknownKey, _useCase.Execute(Valid with { KeyId = [] }, NewNonce()));
        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public void APhonePairedWithoutALockKeyCannotLock()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, "Ancien", out var phone));
        _store.Phone = phone;

        // The identifier of its missing key is empty: it must not match an empty one.
        foreach (var keyId in (byte[][])[TestVectors.LockKeyId, TestVectors.KeyId, []])
        {
            Assert.Equal(PhoneLockOutcome.UnknownKey, _useCase.Execute(Valid with { KeyId = keyId }, NewNonce()));
        }

        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public void UnreadableStoreIsRefused()
    {
        _store.LoadFails = true;

        Assert.Equal(PhoneLockOutcome.StoreUnavailable, _useCase.Execute(Valid, NewNonce()));
    }

    [Fact]
    public void OnlyAcceptedIsSentAsOkAndEveryRefusalHasItsOwnReason()
    {
        Assert.NotEqual(PhoneLockOutcome.Accepted, default);
        Assert.All(Enum.GetValues<PhoneLockOutcome>(), outcome =>
            Assert.Equal(outcome == PhoneLockOutcome.Accepted, outcome.ToResult().Ok));
        Assert.Distinct(Enum.GetValues<PhoneLockOutcome>().Select(outcome => outcome.ToResult().Reason));
        Assert.Equal(ResultReason.InternalError, ((PhoneLockOutcome)99).ToResult().Reason);
    }

    private Nonce NewNonce() => new(TestVectors.NonceBytes, _time);
}
