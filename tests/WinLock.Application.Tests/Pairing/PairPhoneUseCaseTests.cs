using WinLock.Application.Pairing;
using WinLock.Application.Protocol;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Pairing;

public class PairPhoneUseCaseTests
{
    private static readonly PairMessage Valid =
        new(
            TestVectors.PublicKey, TestVectors.LockPublicKey, TestVectors.PhoneName, TestVectors.PairSignature);

    private readonly FakeTimeProvider _time = new();
    private readonly FakePairingStore _store = new();
    private readonly FakeSignatureVerifier _verifier =
        new(TestVectors.PublicKey, TestVectors.PairPayload, TestVectors.PairSignature);
    private readonly FailureLimiter _limiter;
    private readonly PairingWindow _window;
    private readonly PairPhoneUseCase _useCase;
    private int _questions;

    public PairPhoneUseCaseTests()
    {
        _limiter = new FailureLimiter(_time);
        _window = new PairingWindow(_time);
        _useCase = new PairPhoneUseCase(_store, _verifier, _limiter, _window);
        _window.Open();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConfirmedPhoneIsStoredAndTheWindowCloses()
    {
        string? shown = null;

        var outcome = await Execute(Valid, (code, name, _) =>
        {
            Assert.Null(_store.Phone);
            shown = $"{code} {name}";
            return Task.FromResult(true);
        });

        Assert.Equal(PairingOutcome.Paired, outcome);
        Assert.Equal($"{TestVectors.PairingCode} {TestVectors.PhoneName}", shown);
        Assert.Equal(TestVectors.KeyId, _store.Phone!.KeyId);
        Assert.Equal(TestVectors.PhoneName, _store.Phone.Name);
        Assert.Equal(TestVectors.LockKeyId, _store.Phone.LockKeyId);
        Assert.Equal(TestVectors.Address, _store.Phone.Address);
        Assert.False(_window.IsOpen);
    }

    [Fact]
    public async Task ClosedWindowIsRefused()
    {
        _window.Close();

        await AssertRefusedWithoutAsking(PairingOutcome.WindowClosed, Valid);
        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public async Task ExpiredWindowIsRefused()
    {
        _time.Advance(PairingWindow.Duration);

        await AssertRefusedWithoutAsking(PairingOutcome.WindowClosed, Valid);
    }

    [Fact]
    public async Task InvalidSignatureIsRefusedAndLeavesTheWindowOpen()
    {
        await AssertRefusedWithoutAsking(PairingOutcome.InvalidSignature, Valid with { Signature = [1] });

        Assert.True(_window.IsOpen);
        Assert.Equal(PairingOutcome.Paired, await Execute(Valid, Accept));
    }

    [Fact]
    public async Task InvalidPhoneNameIsRefused()
    {
        await AssertRefusedWithoutAsking(PairingOutcome.InvalidPhone, Valid with { PhoneName = new string('a', 65) });
        Assert.Equal(0, _verifier.Calls);
    }

    [Fact]
    public async Task OneKeyForBothUsesIsRefused()
    {
        await AssertRefusedWithoutAsking(
            PairingOutcome.InvalidSignature, Valid with { LockPublicKey = TestVectors.PublicKey });
        Assert.True(_window.IsOpen);
        Assert.Equal(0, _verifier.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task AnUnusableLockKeyIsRefusedBeforeItIsStored(int length) =>
        await AssertRefusedWithoutAsking(
            PairingOutcome.InvalidSignature, Valid with { LockPublicKey = new byte[length] });

    [Fact]
    public async Task ALockKeyThatTheSignatureDoesNotCoverIsRefused()
    {
        var other = TestVectors.LockPublicKey;
        other[^1] ^= 1;

        await AssertRefusedWithoutAsking(PairingOutcome.InvalidSignature, Valid with { LockPublicKey = other });
    }

    [Fact]
    public async Task ANewPairingReplacesTheKeysAndTheAddressTogether()
    {
        Assert.True(PairedPhone.TryCreate([1], "Ancien", out var old, [2], new BluetoothAddress(3)));
        _store.Phone = old;

        Assert.Equal(PairingOutcome.Paired, await Execute(Valid, Accept));

        Assert.False(_store.Phone.Owns(old.KeyId));
        Assert.False(_store.Phone.Owns(old.LockKeyId));
        Assert.Equal(TestVectors.Address, _store.Phone.Address);
    }

    [Fact]
    public async Task ExpiredNonceIsRefused()
    {
        var nonce = NewNonce();
        _time.Advance(Nonce.Validity);

        Assert.Equal(PairingOutcome.NonceExpired, await _useCase.ExecuteAsync(Valid, nonce, TestVectors.Address, Accept, Token));
        Assert.Null(_store.Phone);
    }

    [Fact]
    public async Task RefusedAttemptConsumesTheNonceEvenWithTheWindowClosed()
    {
        var nonce = NewNonce();
        _window.Close();
        await _useCase.ExecuteAsync(Valid, nonce, TestVectors.Address, Accept, Token);
        _window.Open();

        Assert.Equal(PairingOutcome.NonceUsed, await _useCase.ExecuteAsync(Valid, nonce, TestVectors.Address, Accept, Token));
        Assert.Null(_store.Phone);
    }

    [Fact]
    public async Task UserRefusalStoresNothingAndClosesTheWindow()
    {
        Assert.Equal(PairingOutcome.Rejected, await Execute(Valid, (_, _, _) => Task.FromResult(false)));

        Assert.Null(_store.Phone);
        Assert.False(_window.IsOpen);
    }

    [Fact]
    public async Task ConfirmationMayOutliveTheNonce()
    {
        var outcome = await Execute(Valid, (_, _, _) =>
        {
            _time.Advance(TimeSpan.FromSeconds(60));
            return Task.FromResult(true);
        });

        Assert.Equal(PairingOutcome.Paired, outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmationAfterTheWindowExpiredStoresNothing(bool timersEnabled)
    {
        _time.TimersEnabled = timersEnabled;

        var outcome = await Execute(Valid, (_, _, _) =>
        {
            _time.Advance(PairingWindow.Duration);
            return Task.FromResult(true);
        });

        Assert.Equal(PairingOutcome.WindowClosed, outcome);
        Assert.Null(_store.Phone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingTheWindowEndsAnUnansweredQuestion(bool reopen)
    {
        var dismissed = CancellationToken.None;
        var pairing = Execute(Valid, (_, _, token) =>
        {
            dismissed = token;
            return new TaskCompletionSource<bool>().Task;
        });
        Assert.False(pairing.IsCompleted);

        if (reopen)
        {
            _window.Open();
        }
        else
        {
            _window.Close();
        }

        Assert.Equal(PairingOutcome.WindowClosed, await pairing);
        Assert.True(dismissed.IsCancellationRequested);
        Assert.Null(_store.Phone);
        Assert.Equal(reopen, _window.IsOpen);
    }

    [Fact]
    public async Task LostConnectionStoresNothingAndFreesTheWindow()
    {
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var pairing = _useCase.ExecuteAsync(
            Valid, NewNonce(), TestVectors.Address, (_, _, _) => new TaskCompletionSource<bool>().Task, connection.Token);

        await connection.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pairing);
        Assert.Null(_store.Phone);
        Assert.Equal(PairingOutcome.Paired, await Execute(Valid, Accept));
    }

    [Fact]
    public async Task ConnectionLostJustBeforeTheAnswerStoresNothing()
    {
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _useCase.ExecuteAsync(
            Valid,
            NewNonce(),
            TestVectors.Address,
            (_, _, _) =>
            {
                connection.Cancel();
                return Task.FromResult(true);
            },
            connection.Token));
        Assert.Null(_store.Phone);
    }

    [Fact]
    public async Task FailingConfirmationStoresNothingAndFreesTheWindow()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Execute(Valid, (_, _, _) => throw new InvalidOperationException()));

        Assert.Null(_store.Phone);
        Assert.Equal(PairingOutcome.Paired, await Execute(Valid, Accept));
    }

    [Fact]
    public async Task DialogCancelledOnItsOwnIsARefusal()
    {
        var outcome = await Execute(Valid, (_, _, _) => Task.FromCanceled<bool>(new CancellationToken(canceled: true)));

        Assert.Equal(PairingOutcome.Rejected, outcome);
        Assert.Null(_store.Phone);
    }

    [Fact]
    public async Task SecondRequestIsRefusedWhileTheUserIsDeciding()
    {
        var answer = new TaskCompletionSource<bool>();
        var first = Execute(Valid, (_, _, _) => answer.Task);

        await AssertRefusedWithoutAsking(PairingOutcome.WindowClosed, Valid);

        answer.SetResult(true);
        Assert.Equal(PairingOutcome.Paired, await first);
    }

    [Fact]
    public async Task UnreadableStoreIsRefusedWithoutAsking()
    {
        _store.LoadFails = true;

        await AssertRefusedWithoutAsking(PairingOutcome.StoreUnavailable, Valid);
    }

    [Fact]
    public async Task FailedSaveIsReported()
    {
        _store.SaveFails = true;

        Assert.Equal(PairingOutcome.StoreUnavailable, await Execute(Valid, Accept));
        Assert.Null(_store.Phone);
    }

    [Fact]
    public async Task FiveInvalidSignaturesBlockPairing()
    {
        for (var i = 0; i < 5; i++)
        {
            await AssertRefusedWithoutAsking(PairingOutcome.InvalidSignature, Valid with { Signature = [1] });
        }

        await AssertRefusedWithoutAsking(PairingOutcome.TooManyFailures, Valid);
    }

    [Fact]
    public async Task OnlyACompletedPairingClearsTheFailures()
    {
        for (var i = 0; i < 4; i++)
        {
            _limiter.RecordFailure();
        }

        // Anyone can produce a valid signature with their own key.
        await Execute(Valid, (_, _, _) => Task.FromResult(false));
        _limiter.RecordFailure();
        Assert.True(_limiter.IsBlocked);

        _time.Advance(FailureLimiter.BlockDuration);
        for (var i = 0; i < 4; i++)
        {
            _limiter.RecordFailure();
        }

        _window.Open();
        Assert.Equal(PairingOutcome.Paired, await Execute(Valid, Accept));
        _limiter.RecordFailure();
        Assert.False(_limiter.IsBlocked);
    }

    [Fact]
    public void OnlyPairedIsSentAsOk()
    {
        Assert.NotEqual(PairingOutcome.Paired, default);
        Assert.All(Enum.GetValues<PairingOutcome>(), outcome =>
            Assert.Equal(outcome == PairingOutcome.Paired, outcome.ToResult().Ok));
        Assert.Distinct(Enum.GetValues<PairingOutcome>().Select(outcome => outcome.ToResult().Reason));
        Assert.Equal(ResultReason.InternalError, ((PairingOutcome)99).ToResult().Reason);
    }

    private static Task<bool> Accept(string code, string phoneName, CancellationToken cancellationToken) =>
        Task.FromResult(true);

    private Task<PairingOutcome> Execute(PairMessage request, ConfirmPairing confirm) =>
        _useCase.ExecuteAsync(request, NewNonce(), TestVectors.Address, confirm, Token);

    private async Task AssertRefusedWithoutAsking(PairingOutcome expected, PairMessage request)
    {
        var outcome = await Execute(request, (_, _, _) =>
        {
            _questions++;
            return Task.FromResult(true);
        });

        Assert.Equal(expected, outcome);
        Assert.Equal(0, _questions);
        Assert.Null(_store.Phone);
    }

    private Nonce NewNonce() => new(TestVectors.NonceBytes, _time);
}
