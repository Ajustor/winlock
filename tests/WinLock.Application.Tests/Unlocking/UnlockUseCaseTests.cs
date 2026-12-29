using WinLock.Application.Protocol;
using WinLock.Application.Tests.Fakes;
using WinLock.Application.Unlocking;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Unlocking;

public class UnlockUseCaseTests
{
    private static readonly UnlockMessage Valid = new(TestVectors.KeyId, TestVectors.UnlockSignature);
    private static readonly UnlockMessage BadSignature = new(TestVectors.KeyId, [1, 2, 3]);

    private readonly FakeTimeProvider _time = new();
    private readonly FakePairingStore _store = new() { Phone = TestVectors.Phone };
    private readonly FakeSignatureVerifier _verifier =
        new(TestVectors.PublicKey, TestVectors.UnlockPayload, TestVectors.UnlockSignature);
    private readonly FailureLimiter _limiter;
    private readonly UnlockUseCase _useCase;

    public UnlockUseCaseTests()
    {
        _limiter = new FailureLimiter(_time);
        _useCase = new UnlockUseCase(_store, _verifier, _limiter);
    }

    [Fact]
    public void ValidSignatureIsAccepted() =>
        Assert.Equal(UnlockOutcome.Accepted, _useCase.Execute(Valid, NewNonce()));

    [Fact]
    public void ReplayIsRefused()
    {
        var nonce = NewNonce();
        _useCase.Execute(Valid, nonce);

        Assert.Equal(UnlockOutcome.NonceUsed, _useCase.Execute(Valid, nonce));
        Assert.Equal(1, _verifier.Calls);
    }

    [Fact]
    public void RefusedAttemptConsumesTheNonce()
    {
        var nonce = NewNonce();

        Assert.Equal(UnlockOutcome.InvalidSignature, _useCase.Execute(BadSignature, nonce));
        Assert.Equal(UnlockOutcome.NonceUsed, _useCase.Execute(Valid, nonce));
    }

    [Fact]
    public void ExpiredNonceIsRefused()
    {
        var nonce = NewNonce();
        _time.Advance(Nonce.Validity);

        Assert.Equal(UnlockOutcome.NonceExpired, _useCase.Execute(Valid, nonce));
        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public void SignatureOfAnotherConnectionIsRefused() =>
        Assert.Equal(UnlockOutcome.InvalidSignature, _useCase.Execute(Valid, Nonce.Create(_time)));

    [Fact]
    public void WithoutPairedPhoneNothingIsAccepted()
    {
        _store.Phone = null;

        Assert.Equal(UnlockOutcome.NotPaired, _useCase.Execute(Valid, NewNonce()));
        Assert.Equal(0, _verifier.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(32)]
    public void UnknownKeyIdIsRefusedBeforeVerificationAndDoesNotCount(int length)
    {
        var request = new UnlockMessage(new byte[length], TestVectors.UnlockSignature);

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(UnlockOutcome.UnknownKey, _useCase.Execute(request, NewNonce()));
        }

        Assert.Equal(0, _verifier.Calls);
        Assert.False(_limiter.IsBlocked);
    }

    [Fact]
    public void UnreadableStoreIsRefused()
    {
        _store.LoadFails = true;

        Assert.Equal(UnlockOutcome.StoreUnavailable, _useCase.Execute(Valid, NewNonce()));
        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public void FiveInvalidSignaturesBlockEvenAValidOneFor60Seconds()
    {
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(UnlockOutcome.InvalidSignature, _useCase.Execute(BadSignature, NewNonce()));
        }

        Assert.Equal(UnlockOutcome.TooManyFailures, _useCase.Execute(Valid, NewNonce()));
        Assert.Equal(5, _verifier.Calls);

        _time.Advance(FailureLimiter.BlockDuration);
        Assert.Equal(UnlockOutcome.Accepted, _useCase.Execute(Valid, NewNonce()));
    }

    [Fact]
    public void SuccessClearsTheFailures()
    {
        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < 4; i++)
            {
                _useCase.Execute(BadSignature, NewNonce());
            }

            Assert.Equal(UnlockOutcome.Accepted, _useCase.Execute(Valid, NewNonce()));
        }
    }

    [Fact]
    public void SuccessIsRefusedIfTheBlockStartsDuringTheVerification()
    {
        _verifier.DuringVerify = () =>
        {
            for (var i = 0; i < 5; i++)
            {
                _limiter.RecordFailure();
            }
        };

        Assert.Equal(UnlockOutcome.TooManyFailures, _useCase.Execute(Valid, NewNonce()));
    }

    [Fact]
    public void ConcurrentAttemptsOnOneNonceAreVerifiedOnce()
    {
        var nonce = NewNonce();
        var outcomes = new UnlockOutcome[32];

        Parallel.For(0, outcomes.Length, i => outcomes[i] = _useCase.Execute(Valid, nonce));

        Assert.Equal(1, _verifier.Calls);
        Assert.Single(outcomes, UnlockOutcome.Accepted);
        Assert.Equal(outcomes.Length - 1, outcomes.Count(outcome => outcome == UnlockOutcome.NonceUsed));
    }

    [Fact]
    public void OnlyAcceptedIsSentAsOk()
    {
        Assert.NotEqual(UnlockOutcome.Accepted, default);
        Assert.All(Enum.GetValues<UnlockOutcome>(), outcome =>
            Assert.Equal(outcome == UnlockOutcome.Accepted, outcome.ToResult().Ok));
        Assert.Equal(ResultReason.InternalError, ((UnlockOutcome)99).ToResult().Reason);
    }

    [Fact]
    public void EveryRefusalHasItsOwnReason() =>
        Assert.Distinct(Enum.GetValues<UnlockOutcome>().Select(outcome => outcome.ToResult().Reason));

    private Nonce NewNonce() => new(TestVectors.NonceBytes, _time);
}
