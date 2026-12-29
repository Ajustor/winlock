using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Presence;

/// <summary>Every rule of the watch, with a simulated phone and a clock moved by hand.</summary>
public sealed class PhoneWatcherTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly CallJournal _journal = new();
    private readonly FakeEventLog _log = new();
    private readonly FakePairingStore _store = new() { Phone = TestVectors.Phone.WithAddress(TestVectors.Address) };
    private readonly FakePhonePresence _presence = new();
    private readonly FakePhoneTransport _transport = new();
    private readonly FakeWindowsSession _session;
    private readonly LockController _controller;
    private readonly PhoneWatcher _watcher;

    public PhoneWatcherTests()
    {
        _session = new FakeWindowsSession(_journal);
        _controller = new LockController(
            new FakeLockScreen(_journal),
            new FakeInputBlocker(_journal),
            _session,
            new FakePowerManager(_journal),
            new FakeGuardianLink(_journal),
            new PairingWindow(_time),
            _log);
        _watcher = new PhoneWatcher(_controller, _store, _presence, _transport, _time, _log);
    }

    private bool IsLocked => _controller.State == LockState.Locked;

    public void Dispose()
    {
        _watcher.Dispose();
        _controller.Dispose();
        Assert.False(_presence.HasOverlapped);
    }

    [Fact]
    public async Task LocksAfterThreeMissesInARowAndSaysWhy()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;

        await TickAsync(2);
        Assert.Equal(LockState.Unlocked, _controller.State);

        await TickAsync();
        Assert.True(IsLocked);
        Assert.Contains(
            "Automatic lock: the phone is gone, 3 probes without an answer, last answer 30 s ago.", _log.Messages);
        Assert.Equal(4, _presence.Probes.Count);
        Assert.All(_presence.Probes, address => Assert.Equal(TestVectors.Address, address));
    }

    [Fact]
    public async Task ProbesEveryTenSeconds()
    {
        await StartArmedAsync();
        for (var i = 1; i < 10; i++)
        {
            Assert.Equal(i, _presence.Probes.Count);
            Assert.Equal(PhoneWatcher.Period, _time.UntilNextTimer);
            await TickAsync();
        }

        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task AShortCutDoesNotLock()
    {
        await StartArmedAsync();
        for (var i = 0; i < 5; i++)
        {
            _presence.Result = PhoneProbe.Missed;
            await TickAsync(2);
            _presence.Result = PhoneProbe.Answered;
            await TickAsync();
        }

        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task NeverLocksLessThanTwentySecondsAfterTheLastAnswer()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        _time.Advance(PhoneWatcher.Period - TimeSpan.FromTicks(1));
        _watcher.OnAuthenticated();
        var answer = _time.GetTimestamp();

        while (!IsLocked)
        {
            await TickAsync();
        }

        Assert.InRange(
            _time.GetElapsedTime(answer), PhoneWatcher.MinSilence, PhoneWatcher.MinSilence + TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task WithoutAFirstAnswerNothingLocks()
    {
        _presence.Result = PhoneProbe.Missed;
        await StartAsync();

        await TickAsync(20);
        Assert.Equal(LockState.Unlocked, _controller.State);

        _presence.Result = PhoneProbe.Answered;
        await TickAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(PhoneWatcher.MaxMisses);
        Assert.True(IsLocked);
    }

    [Theory]
    [InlineData("result")]
    [InlineData("bluetooth off")]
    [InlineData("bluetooth lost during the probe")]
    [InlineData("exception")]
    [InlineData("unreadable configuration")]
    [InlineData("sleep")]
    [InlineData("sleep during the probe")]
    [InlineData("timeout")]
    public async Task WithoutAConclusionThePhoneMustAnswerAgain(string cause)
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);

        await CauseAsync(cause);
        await TickAsync(10);
        Assert.Equal(LockState.Unlocked, _controller.State);

        _presence.Result = PhoneProbe.Answered;
        await TickAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(PhoneWatcher.MaxMisses);
        Assert.True(IsLocked);
    }

    [Fact]
    public async Task AFailureThatRepeatsIsLoggedOnceWithoutItsMessage()
    {
        await StartArmedAsync();
        _presence.Failure = new InvalidOperationException("A1:B2:C3");

        await TickAsync(20);

        Assert.Single(_log.Messages, message => message.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Messages, message => message.Contains("A1:B2:C3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProbesOnlyWhileUnlocked()
    {
        await StartArmedAsync();
        await _controller.LockAsync();
        await TickAsync(5);
        Assert.Single(_presence.Probes);

        _session.RaiseSecureDesktop();
        _session.RaiseLocked();
        await _controller.DrainAsync();
        await TickAsync(5);
        Assert.Single(_presence.Probes);

        _session.RaiseUnlocked();
        await _controller.DrainAsync();
        await TickAsync(5);
        Assert.Equal(6, _presence.Probes.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EachOpeningOfTheSessionNeedsItsOwnAnswer(bool isAuthenticated)
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);

        // Between two probes: the watcher never sees the locked state.
        await ReopenAsync();
        if (isAuthenticated)
        {
            _watcher.OnAuthenticated();
        }

        await TickAsync(2);
        Assert.Equal(LockState.Unlocked, _controller.State);
        await TickAsync(5);
        Assert.Equal(isAuthenticated, IsLocked);
    }

    [Fact]
    public async Task AProbeStartedBeforeALockSaysNothingAfterIt()
    {
        var pending = await StartLastProbeAsync();
        await ReopenAsync();

        await EndProbeAsync(pending, PhoneProbe.Missed);
        await TickAsync(10);

        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task ASignatureDuringAProbeOutweighsIt()
    {
        var pending = await StartLastProbeAsync();
        _watcher.OnAuthenticated();

        await EndProbeAsync(pending, PhoneProbe.Missed);
        await TickAsync(2);
        Assert.Equal(LockState.Unlocked, _controller.State);

        await TickAsync();
        Assert.True(IsLocked);
    }

    [Fact]
    public async Task ANewPhoneDuringAProbeIsNotJudgedByThePreviousOne()
    {
        var other = new BluetoothAddress(42);
        var pending = await StartLastProbeAsync();
        _store.Phone = TestVectors.Phone.WithAddress(other);
        _watcher.OnAuthenticated();

        await EndProbeAsync(pending, PhoneProbe.Missed);
        Assert.Equal(LockState.Unlocked, _controller.State);

        await TickAsync();
        Assert.Equal(other, _presence.Probes[^1]);
    }

    [Fact]
    public async Task TheSettingStopsTheProbesAndTurningItOnAgainNeedsANewAnswer()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);

        _watcher.SetEnabled(false);
        await TickAsync(5);
        Assert.False(_store.LocksWhenPhoneLeaves);
        Assert.Equal(3, _presence.Probes.Count);

        _watcher.SetEnabled(true);
        await TickAsync(5);
        Assert.True(_store.LocksWhenPhoneLeaves);
        Assert.Equal(8, _presence.Probes.Count);
        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task ASettingThatCannotBeSavedChangesNothing()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        _store.SaveFails = true;

        Assert.Throws<PairingStoreException>(() => _watcher.SetEnabled(false));

        await TickAsync(PhoneWatcher.MaxMisses);
        Assert.True(IsLocked);
    }

    [Fact]
    public async Task WithoutAnAddressOrAPhoneNothingIsAsked()
    {
        _store.Phone = TestVectors.Phone;
        await StartAsync();
        await TickAsync(3);
        _store.Phone = null;
        await TickAsync(3);

        Assert.Empty(_presence.Probes);
    }

    [Fact]
    public async Task AConnectionInProgressIsNotDisturbedAndIsNotAnAnswer()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);

        _watcher.OnConnected();
        await TickAsync(60);
        Assert.Equal(3, _presence.Probes.Count);
        Assert.Equal(LockState.Unlocked, _controller.State);

        _watcher.OnDisconnected();
        await TickAsync();
        Assert.True(IsLocked);
    }

    [Fact]
    public async Task AProbeThatFailsWhileThePhoneConnectsIsIgnored()
    {
        var pending = await StartLastProbeAsync();
        _watcher.OnConnected();

        await EndProbeAsync(pending, PhoneProbe.Missed);

        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task AProbeThatNeverEndsIsNotRepeated()
    {
        var pending = await StartLastProbeAsync();
        _time.Advance(PhoneWatcher.ProbeTimeout);
        await IdleAsync();

        await TickAsync(20);
        Assert.Equal(4, _presence.Probes.Count);
        Assert.Equal(LockState.Unlocked, _controller.State);

        await ReleaseAsync(pending);
        Assert.Equal(5, _presence.Probes.Count);
    }

    [Theory]
    [InlineData("setting")]
    [InlineData("signature")]
    [InlineData("connection")]
    [InlineData("lock then unlock")]
    [InlineData("quit")]
    [InlineData("dispose")]
    public async Task ALockAlreadyDecidedIsAbandonedIfItsReasonIsGone(string change)
    {
        // The queue is held, so that the decision waits there while something else happens.
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);
        using var held = new ManualResetEventSlim();
        _controller.Ping(() => held.Wait(FakePhone.Patience));
        var earlier = change switch
        {
            "lock then unlock" => Task.WhenAll(_controller.LockAsync(), _controller.UnlockByPhoneAsync()),
            "quit" => _controller.StopAsync(),
            _ => Task.CompletedTask,
        };
        _time.Advance(PhoneWatcher.Period);
        await WaitUntilAsync(() => _presence.Probes.Count == 4);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        switch (change)
        {
            case "setting":
                _watcher.SetEnabled(false);
                break;
            case "signature":
                _watcher.OnAuthenticated();
                break;
            case "connection":
                _watcher.OnConnected();
                break;
            case "dispose":
                var disposal = Task.Run(_watcher.Dispose, TestContext.Current.CancellationToken);
                await Task.Delay(50, TestContext.Current.CancellationToken);
                held.Set();
                await disposal;
                break;
        }

        held.Set();
        await earlier;
        await _controller.DrainAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(LockState.Unlocked, _controller.State);
        Assert.DoesNotContain(_log.Messages, message => message.StartsWith("Automatic lock", StringComparison.Ordinal));
    }

    [Fact]
    public async Task QuittingDoesNotWaitForAProbe()
    {
        var pending = await StartLastProbeAsync();

        await Task.Run(_watcher.Dispose, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

        pending.SetResult(PhoneProbe.Missed);
        await _controller.DrainAsync();
        Assert.Equal(LockState.Unlocked, _controller.State);
    }

    [Fact]
    public async Task NoLogContainsTheAddress()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(PhoneWatcher.MaxMisses);

        Assert.True(IsLocked);
        Assert.DoesNotContain(
            _log.Messages, message => message.Contains(TestVectors.Address.ToHex(), StringComparison.OrdinalIgnoreCase));
    }

    private async Task CauseAsync(string cause)
    {
        switch (cause)
        {
            case "result":
                _presence.Result = PhoneProbe.Inconclusive;
                await TickAsync();
                break;
            case "bluetooth off":
                _transport.State = PhoneTransportState.BluetoothOff;
                await TickAsync();
                Assert.Equal(3, _presence.Probes.Count);
                break;
            case "bluetooth lost during the probe":
                var lost = await StartProbeAsync();
                _transport.State = PhoneTransportState.Unavailable;
                await EndProbeAsync(lost, PhoneProbe.Missed);
                break;
            case "exception":
                _presence.Failure = new InvalidOperationException();
                await TickAsync();
                break;
            case "unreadable configuration":
                _store.LoadFails = true;
                await TickAsync();
                break;
            case "sleep":
                _time.Advance(TimeSpan.FromHours(1));
                await IdleAsync();
                break;
            case "sleep during the probe":
                var asleep = await StartProbeAsync();
                _time.TimersEnabled = false;
                _time.Advance(TimeSpan.FromHours(1));
                await EndProbeAsync(asleep, PhoneProbe.Missed);
                _time.TimersEnabled = true;
                break;
            default:
                var stuck = await StartProbeAsync();
                _time.Advance(PhoneWatcher.ProbeTimeout);
                await IdleAsync();
                await ReleaseAsync(stuck);
                break;
        }

        _presence.Result = PhoneProbe.Missed;
        _presence.Failure = null;
        _store.LoadFails = false;
        _transport.State = PhoneTransportState.Listening;
    }

    private async Task StartAsync()
    {
        _watcher.Start();
        await IdleAsync();
    }

    private async Task StartArmedAsync()
    {
        await StartAsync();
        Assert.Single(_presence.Probes);
    }

    /// <summary>One more miss would lock, and its probe is in progress.</summary>
    private async Task<TaskCompletionSource<PhoneProbe>> StartLastProbeAsync()
    {
        await StartArmedAsync();
        _presence.Result = PhoneProbe.Missed;
        await TickAsync(2);
        return await StartProbeAsync();
    }

    private async Task<TaskCompletionSource<PhoneProbe>> StartProbeAsync()
    {
        var pending = new TaskCompletionSource<PhoneProbe>(TaskCreationOptions.RunContinuationsAsynchronously);
        var probes = _presence.Probes.Count;
        _presence.Pending = pending;
        _time.Advance(PhoneWatcher.Period);
        await WaitUntilAsync(() => _presence.Probes.Count == probes + 1);
        return pending;
    }

    private async Task EndProbeAsync(TaskCompletionSource<PhoneProbe> pending, PhoneProbe result)
    {
        _presence.Pending = null;
        pending.SetResult(result);
        await IdleAsync();
    }

    /// <summary>
    /// Ends a probe that the watcher has given up, then waits for the next one: the end of the first reaches
    /// the watcher on another thread.
    /// </summary>
    private async Task ReleaseAsync(TaskCompletionSource<PhoneProbe> abandoned)
    {
        var probes = _presence.Probes.Count;
        _presence.Pending = null;
        abandoned.SetResult(PhoneProbe.Missed);
        using var stop = new CancellationTokenSource(FakePhone.Patience);
        while (_presence.Probes.Count == probes)
        {
            await Task.Delay(1, stop.Token);
            await TickAsync();
        }
    }

    private async Task ReopenAsync()
    {
        Assert.True(await _controller.LockAsync());
        Assert.True(await _controller.UnlockByPhoneAsync());
    }

    private async Task TickAsync(int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            _time.Advance(_time.UntilNextTimer!.Value);
            await IdleAsync();
        }
    }

    /// <summary>
    /// Waits for the pause between two steps: the only timer that is both due soon and not due yet. The
    /// limit of a probe is longer than any pause.
    /// </summary>
    private Task IdleAsync() =>
        WaitUntilAsync(() => _time.UntilNextTimer is { } due && due > TimeSpan.Zero && due <= PhoneWatcher.Period);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var stop = new CancellationTokenSource(FakePhone.Patience);
        while (!condition())
        {
            await Task.Delay(1, stop.Token);
        }
    }
}
