using WinLock.Application.Locking;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Locking;

public sealed class LockControllerTests : IDisposable
{
    private readonly CallJournal _journal = new();
    private readonly FakeLockScreen _screen;
    private readonly FakeInputBlocker _input;
    private readonly FakeWindowsSession _session;
    private readonly FakeGuardianLink _guardian;
    private readonly FakeEventLog _log = new();
    private readonly PairingWindow _pairing = new(new FakeTimeProvider());
    private readonly LockController _controller;
    private int _releaseFailures;

    public LockControllerTests()
    {
        _screen = new FakeLockScreen(_journal);
        _input = new FakeInputBlocker(_journal);
        _session = new FakeWindowsSession(_journal);
        _guardian = new FakeGuardianLink(_journal);
        _controller = new LockController(
            _screen,
            _input,
            _session,
            new FakePowerManager(_journal),
            _guardian,
            _pairing,
            _log,
            () => _journal.Record("before"));
        _controller.ReleaseFailed += () => _releaseFailures++;
    }

    public void Dispose() => _controller.Dispose();

    [Fact]
    public async Task LockPreparesThenBlocksThenCovers()
    {
        Assert.True(await _controller.LockAsync());

        Assert.Equal(LockState.Locked, _controller.State);
        Assert.Equal(["before", "guardian.Arm", "session.Watch", "input.Block", "screen.Show", "power.KeepAwake"], _journal.Calls);
    }

    [Fact]
    public async Task ThePhoneUnlocksOnlyFromLocked()
    {
        Assert.False(await _controller.UnlockByPhoneAsync());

        await LockAsync();
        Assert.True(await _controller.UnlockByPhoneAsync());

        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Equal(["session.Unwatch", "guardian.Disarm", "screen.Hide", "input.Unblock", "power.AllowSleep"], _journal.Calls);
        Assert.False(await _controller.UnlockByPhoneAsync());
    }

    [Fact]
    public async Task ThePhoneCannotOpenWindows()
    {
        await LockAsync();
        _session.RaiseSecureDesktop();
        Assert.False(await _controller.UnlockByPhoneAsync());

        _session.RaiseLocked();
        Assert.False(await _controller.UnlockByPhoneAsync());

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.DoesNotContain("screen.Hide", _journal.Calls);
    }

    [Fact]
    public async Task EachOpeningOfTheSessionHasItsNumber()
    {
        var first = _controller.Openings;
        await LockAsync();
        Assert.Equal(first, _controller.Openings);

        await _controller.UnlockByPhoneAsync();
        var second = _controller.Openings;
        Assert.NotEqual(first, second);

        _session.RaiseLocked();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.NotEqual(second, _controller.Openings);
    }

    [Fact]
    public async Task AnAutomaticLockSaysWhyAndIsAbandonedIfItIsNoLongerWanted()
    {
        Assert.False(await _controller.LockAsync("too late", () => false));
        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Empty(_log.Messages);

        Assert.True(await _controller.LockAsync("the reason", () => true));
        Assert.Contains("Automatic lock: the reason.", _log.Messages);

        var isAsked = false;
        Assert.False(await _controller.LockAsync("already locked", () => isAsked = true));
        Assert.False(isAsked);
    }

    [Fact]
    public async Task ProtectionIsConfirmedByTheBlackScreenOrByWindows()
    {
        Assert.False(await _controller.WaitUntilProtectedAsync());

        await LockAsync();
        Assert.True(await _controller.WaitUntilProtectedAsync());

        _session.RaiseSecureDesktop();
        var isProtected = _controller.WaitUntilProtectedAsync();
        await _controller.DrainAsync();
        Assert.False(isProtected.IsCompleted);

        _session.RaiseLocked();
        Assert.True(await isProtected);
        Assert.True(await _controller.WaitUntilProtectedAsync());
    }

    [Fact]
    public async Task LockingTwiceCoversOnce()
    {
        await LockAsync();

        Assert.False(await _controller.LockAsync());

        Assert.Empty(_journal.Calls);
        Assert.Equal(LockState.Locked, _controller.State);
    }

    [Theory]
    [InlineData("screen")]
    [InlineData("input")]
    [InlineData("session")]
    [InlineData("desktop")]
    [InlineData("guardian")]
    [InlineData("reported")]
    public async Task AnAnomalyAsksForWindowsAndKeepsTheProtectionUntilConfirmed(string source)
    {
        await LockAsync();

        RaiseAnomaly(source);
        await _controller.DrainAsync();

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.Equal(["session.RequestLock", "session.Unwatch"], _journal.Calls);

        _journal.Clear();
        _session.RaiseLocked();
        await _controller.DrainAsync();
        Assert.Equal(["input.Unblock"], _journal.Calls);

        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Equal(["input.Unblock", "guardian.Disarm", "screen.Hide", "input.Unblock", "power.AllowSleep"], _journal.Calls);
    }

    [Theory]
    [InlineData("screen")]
    [InlineData("input")]
    [InlineData("session")]
    [InlineData("desktop")]
    [InlineData("guardian")]
    [InlineData("reported")]
    public async Task AnAnomalyWhileUnlockedDoesNothing(string source)
    {
        RaiseAnomaly(source);
        await _controller.DrainAsync();

        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Empty(_journal.Calls);
    }

    [Fact]
    public async Task RepeatedAnomaliesAskForWindowsOnce()
    {
        await LockAsync();

        _session.RaiseSecureDesktop();
        _screen.RaiseFailed();
        _input.RaiseFailed();
        await _controller.DrainAsync();

        Assert.Single(_journal.Calls, "session.RequestLock");
    }

    [Fact]
    public async Task WindowsUnlockWithoutAConfirmedLockReleasesNothing()
    {
        await LockAsync();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.Equal(LockState.Locked, _controller.State);

        _session.RaiseSecureDesktop();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.DoesNotContain("screen.Hide", _journal.Calls);
        Assert.DoesNotContain("input.Unblock", _journal.Calls);
    }

    [Fact]
    public async Task WindowsLockWhileLockedLetsThePinBeTypedAndKeepsTheScreen()
    {
        await LockAsync();

        _session.RaiseLocked();
        await _controller.DrainAsync();

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.Equal(["session.Unwatch", "input.Unblock"], _journal.Calls);
    }

    [Fact]
    public async Task WindowsLockWhileUnlockedIsLeftToWindows()
    {
        await _controller.OpenPairingAsync();

        _session.RaiseLocked();
        await _controller.DrainAsync();

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.False(_pairing.IsOpen);
        Assert.False(await _controller.LockAsync());
        Assert.False(await _controller.OpenPairingAsync());

        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Equal(["input.Unblock"], _journal.Calls);

        _journal.Clear();
        Assert.True(await _controller.LockAsync());
    }

    [Theory]
    [InlineData("guardian.Arm")]
    [InlineData("session.Watch")]
    [InlineData("input.Block")]
    [InlineData("screen.Show")]
    public async Task APartialLockAsksForWindowsAndKeepsWhatWorks(string failing)
    {
        _journal.Fail(failing);

        Assert.False(await _controller.LockAsync());

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.Single(_journal.Calls, "session.RequestLock");
        Assert.Contains("input.Block", _journal.Calls);
        Assert.Contains("screen.Show", _journal.Calls);
        Assert.DoesNotContain("input.Unblock", _journal.Calls);
        Assert.DoesNotContain("screen.Hide", _journal.Calls);
        Assert.Contains("power.KeepAwake", _journal.Calls);

        _session.RaiseLocked();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.Contains("screen.Hide", _journal.Calls);
    }

    [Fact]
    public async Task AFailedHookIsReportedToWindowsBeforeTheScreenIsShown()
    {
        _journal.Fail("input.Block");

        await _controller.LockAsync();

        var calls = _journal.Calls.ToList();
        Assert.True(calls.IndexOf("session.RequestLock") < calls.IndexOf("screen.Show"));
    }

    [Fact]
    public async Task AFailedPreparationBlocksAndShowsNothing()
    {
        _journal.Fail("before");

        Assert.False(await _controller.LockAsync());

        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.Contains("session.RequestLock", _journal.Calls);
        Assert.DoesNotContain("input.Block", _journal.Calls);
        Assert.DoesNotContain("screen.Show", _journal.Calls);
    }

    [Fact]
    public async Task FailedSleepPreventionDoesNotCancelTheLock()
    {
        _journal.Fail("power.KeepAwake");

        Assert.True(await _controller.LockAsync());

        Assert.Equal(LockState.Locked, _controller.State);
        Assert.Contains(_log.Messages, message => message.Contains("Sleep prevention failed", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("screen.Hide")]
    [InlineData("input.Unblock")]
    public async Task AFailedReleaseIsReportedAfterTryingEverything(string failing)
    {
        await LockAsync();
        _journal.Fail(failing);

        Assert.True(await _controller.UnlockByPhoneAsync());

        Assert.Equal(1, _releaseFailures);
        Assert.Contains("screen.Hide", _journal.Calls);
        Assert.Contains("input.Unblock", _journal.Calls);
    }

    [Fact]
    public async Task FailedUnblockingOnTheWindowsLockIsRetriedAtUnlock()
    {
        await LockAsync();
        _journal.Fail("input.Unblock");
        _session.RaiseLocked();
        await _controller.DrainAsync();
        Assert.Equal(0, _releaseFailures);

        _journal.During.Clear();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();

        Assert.Equal(0, _releaseFailures);
        Assert.Equal(2, _journal.Calls.Count(call => call == "input.Unblock"));
    }

    [Fact]
    public async Task PairingOpensOnlyWhileUnlockedAndEveryLockClosesIt()
    {
        Assert.True(await _controller.OpenPairingAsync());
        Assert.True(_pairing.IsOpen);

        await _controller.LockAsync();

        Assert.False(_pairing.IsOpen);
        Assert.False(await _controller.OpenPairingAsync());
        Assert.False(_pairing.IsOpen);
    }

    [Fact]
    public async Task AFailingPairingCallbackDoesNotCancelTheLock()
    {
        await _controller.OpenPairingAsync();
        Assert.True(_pairing.TryBegin(out var request));
        using var registration = request.WindowClosed.Register(() => throw new InvalidOperationException("dialog"));

        Assert.True(await _controller.LockAsync());

        Assert.False(_pairing.IsOpen);
        request.Dispose();
    }

    [Fact]
    public async Task QuittingIsRefusedUnlessUnlocked()
    {
        await _controller.LockAsync();
        Assert.False(await _controller.StopAsync());

        _session.RaiseSecureDesktop();
        Assert.False(await _controller.StopAsync());

        _session.RaiseLocked();
        Assert.False(await _controller.StopAsync());

        _session.RaiseUnlocked();
        Assert.True(await _controller.StopAsync());
    }

    [Fact]
    public async Task NothingLocksOnceQuittingIsAllowed()
    {
        await _controller.OpenPairingAsync();
        Assert.True(await _controller.StopAsync());

        Assert.False(_pairing.IsOpen);
        Assert.False(await _controller.LockAsync());
        Assert.False(await _controller.OpenPairingAsync());
        Assert.Empty(_journal.Calls);
    }

    [Fact]
    public async Task ALockQueuedBeforeQuittingWins()
    {
        var locking = _controller.LockAsync();
        var stopping = _controller.StopAsync();

        Assert.True(await locking);
        Assert.False(await stopping);
    }

    [Fact]
    public async Task AnEventRaisedDuringTheLockIsHandledAfterIt()
    {
        // A synchronous handler would deadlock here, or ask for Windows before the screen is shown.
        _journal.During["input.Block"] = _session.RaiseSecureDesktop;

        await _controller.LockAsync();
        await _controller.DrainAsync();

        var calls = _journal.Calls.ToList();
        Assert.Equal(LockState.WindowsLocked, _controller.State);
        Assert.True(calls.IndexOf("screen.Show") < calls.IndexOf("session.RequestLock"));
    }

    [Fact]
    public async Task CallersAreNotBlockedWhileAPortWaits()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _journal.During["screen.Show"] = () =>
        {
            entered.Set();
            release.Wait(TestContext.Current.CancellationToken);
        };

        // As the UI thread does: it must stay free to show the screen while the lock waits for it.
        var locking = _controller.LockAsync();
        entered.Wait(TestContext.Current.CancellationToken);
        var second = _controller.LockAsync();
        _session.RaiseSecureDesktop();
        Assert.False(locking.IsCompleted);
        Assert.False(second.IsCompleted);

        release.Set();
        Assert.True(await locking);
        Assert.False(await second);
    }

    [Fact]
    public async Task ConcurrentRequestsNeverInterleave()
    {
        var running = 0;
        var overlapped = false;
        void Check()
        {
            overlapped |= Interlocked.Increment(ref running) != 1;
            Thread.SpinWait(200);
            Interlocked.Decrement(ref running);
        }

        foreach (var call in (string[])["before", "input.Block", "screen.Show", "input.Unblock", "screen.Hide"])
        {
            _journal.During[call] = Check;
        }

        var token = TestContext.Current.CancellationToken;
        await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(
            () => i % 2 == 0 ? _controller.LockAsync() : _controller.UnlockByPhoneAsync(), token)));

        Assert.False(overlapped);
        var covers = _journal.Calls.Count(call => call == "screen.Show");
        var releases = _journal.Calls.Count(call => call == "screen.Hide");
        Assert.Equal(_controller.State == LockState.Locked ? 1 : 0, covers - releases);
    }

    [Fact]
    public async Task AMissingGuardianIsReportedToWindowsBeforeAnythingElse()
    {
        _journal.Fail("guardian.Arm");

        Assert.False(await _controller.LockAsync());

        Assert.Equal(["before", "guardian.Arm", "session.RequestLock"], _journal.Calls.Take(3));
    }

    [Fact]
    public async Task TheGuardianStaysArmedUntilTheSessionIsLegitimatelyOpen()
    {
        await LockAsync();
        _session.RaiseSecureDesktop();
        _session.RaiseLocked();
        await _controller.DrainAsync();
        Assert.DoesNotContain("guardian.Disarm", _journal.Calls);

        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        Assert.Single(_journal.Calls, "guardian.Disarm");
    }

    [Fact]
    public async Task WindowsLockWhileUnlockedLeavesTheGuardianAlone()
    {
        _session.RaiseLocked();
        _session.RaiseUnlocked();
        await _controller.DrainAsync();

        Assert.DoesNotContain(_journal.Calls, call => call.StartsWith("guardian", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AGuardianThatDoesNotDisarmDoesNotKeepTheScreenBlack()
    {
        await LockAsync();
        _journal.Fail("guardian.Disarm");

        Assert.True(await _controller.UnlockByPhoneAsync());

        Assert.Equal(0, _releaseFailures);
        Assert.Contains("screen.Hide", _journal.Calls);
        Assert.Contains("input.Unblock", _journal.Calls);
    }

    [Fact]
    public async Task ALossReportedAfterTheUnlockDoesNotLockWindows()
    {
        await LockAsync();
        var unlocking = _controller.UnlockByPhoneAsync();
        _guardian.RaiseFailed();

        Assert.True(await unlocking);
        await _controller.DrainAsync();
        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.DoesNotContain("session.RequestLock", _journal.Calls);
    }

    [Fact]
    public async Task ThePingIsAnsweredOnlyWhenTheQueueMoves()
    {
        using var release = new ManualResetEventSlim();
        using var answered = new ManualResetEventSlim();
        _journal.During["screen.Show"] = () => release.Wait(TestContext.Current.CancellationToken);
        var locking = _controller.LockAsync();

        _controller.Ping(answered.Set);
        Assert.False(answered.Wait(100, TestContext.Current.CancellationToken));

        release.Set();
        Assert.True(await locking);
        Assert.True(answered.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARequestAfterDisposalIsRefused()
    {
        Assert.True(await _controller.StopAsync());
        _controller.Dispose();

        Assert.False(await _controller.LockAsync());
        _session.RaiseLocked();
    }

    private async Task LockAsync()
    {
        Assert.True(await _controller.LockAsync());
        _journal.Clear();
    }

    private void RaiseAnomaly(string source)
    {
        switch (source)
        {
            case "screen":
                _screen.RaiseFailed();
                break;
            case "input":
                _input.RaiseFailed();
                break;
            case "session":
                _session.RaiseFailed();
                break;
            case "guardian":
                _guardian.RaiseFailed();
                break;
            case "desktop":
                _session.RaiseSecureDesktop();
                break;
            default:
                _controller.ReportAnomaly("test");
                break;
        }
    }
}
