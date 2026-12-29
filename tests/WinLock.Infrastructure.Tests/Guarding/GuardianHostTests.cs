using System.Diagnostics;
using WinLock.Application.Guarding;
using WinLock.Infrastructure.Guarding;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Guarding;

/// <summary>
/// The real loop of the guardian, on a thread of this process, with a real pipe. A harmless child stands
/// for the application, and Windows is simulated: no test locks the session.
/// </summary>
public sealed class GuardianHostTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly MemoryLog _log = new();
    private readonly HarmlessProcess _app = new();
    private volatile bool _isSessionLocked;
    private volatile bool _locksAreIgnored;
    private int _requests;

    public void Dispose() => _app.Dispose();

    [Fact]
    public void TheEndOfAnArmedApplicationLocksWindowsAtOnce()
    {
        using var link = StartLink(TimeProvider.System, [], out var guardian);
        link.Arm();
        Assert.Equal(0, _requests);

        var elapsed = Stopwatch.StartNew();
        _app.Kill();

        Assert.True(guardian.Ended.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(2), $"{elapsed.Elapsed}");
        Assert.Equal(1, _requests);
    }

    [Fact]
    public void TheLockIsRequestedUntilWindowsConfirms()
    {
        _locksAreIgnored = true;
        using var link = StartLink(TimeProvider.System, [], out var guardian);
        link.Arm();

        _app.Kill();
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref _requests) >= 3, Patience));
        Assert.False(guardian.Ended.IsSet);

        _isSessionLocked = true;
        Assert.True(guardian.Ended.Wait(Patience, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEndOfAnApplicationThatIsNotLockedLocksNothing(bool wasLocked)
    {
        using var link = StartLink(TimeProvider.System, [], out var guardian);
        if (wasLocked)
        {
            link.Arm();
            link.Disarm();
        }

        _app.Kill();

        Assert.True(guardian.Ended.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(0, _requests);
    }

    [Fact]
    public void QuittingEndsTheGuardianWithoutTouchingAnything()
    {
        var link = StartLink(TimeProvider.System, [], out var guardian);

        link.Dispose();

        Assert.True(guardian.Ended.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(0, _requests);
        Assert.False(_app.HasExited);
    }

    [Fact]
    public void AFrozenApplicationLocksWindowsThenIsEnded()
    {
        // The process is alive and its link too, but one of its threads no longer answers.
        var time = new FakeTimeProvider();
        var isFrozen = false;
        using var link = StartLink(
            time,
            [new Responder("ui", answer =>
            {
                if (!Volatile.Read(ref isFrozen))
                {
                    answer();
                }
            })],
            out var guardian);
        link.Arm();
        Advance(time, 8);
        Assert.Equal(0, _requests);
        Assert.False(_app.HasExited);

        Volatile.Write(ref isFrozen, true);
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                Advance(time, 1);
                return guardian.Ended.IsSet;
            },
            Patience));

        Assert.True(_app.HasExited);
        Assert.Equal(1, _requests);
    }

    [Fact]
    public void AWatchedProcessMustExist()
    {
        _app.Kill();
        Assert.True(SpinWait.SpinUntil(() => _app.HasExited, Patience));

        Assert.ThrowsAny<Exception>(() => new WatchedProcess(int.MaxValue - 3));
    }

    [Fact]
    public void TheExecutableOfAProcessIsKnown()
    {
        using var self = new WatchedProcess(Environment.ProcessId);

        Assert.Equal(Environment.ProcessPath, self.Path, ignoreCase: true);
    }

    [Fact]
    public void AProcessThatIsNotTheApplicationIsRefused()
    {
        var elsewhere = Path.Combine(AppContext.BaseDirectory, "WinLock.App.exe");

        Assert.Throws<UnauthorizedAccessException>(() => GuardianHost.Watch("unused", _app.Id, elsewhere, _log));
    }

    /// <summary>Small steps, with time for both loops to run in between: a jump would look like a sleep.</summary>
    private static void Advance(FakeTimeProvider time, int steps)
    {
        for (var i = 0; i < steps; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(500));
            Thread.Sleep(300);
        }
    }

    private GuardianLink StartLink(TimeProvider time, IReadOnlyList<Responder> responders, out InProcessGuardian guardian)
    {
        guardian = new InProcessGuardian(this, time);
        var link = new GuardianLink(guardian, time, _log, Patience);
        link.Start(responders);

        // From here on, the guardian holds the child: killing it is seen as the end of the application.
        Assert.True(SpinWait.SpinUntil(() => _log.Messages.Contains("Guardian connected."), Patience));
        return link;
    }

    /// <summary>Same exchanges as with the real process, without starting it.</summary>
    private sealed class InProcessGuardian(GuardianHostTests test, TimeProvider time) : IGuardianLauncher, IGuardianPeer
    {
        private GuardChannel? _channel;

        public ManualResetEventSlim Ended { get; } = new();

        public bool IsConnected => _channel is not null;

        public bool IsClosed => _channel!.IsClosed;

        public bool HasExited => Ended.IsSet;

        public IGuardianPeer Launch(Action changed)
        {
            var name = GuardPipe.NewName();
            var server = GuardPipe.CreateServer(name);
            var accepting = GuardPipe.AcceptAsync(server, Environment.ProcessId, test._log, CancellationToken.None);
            new Thread(() => Run(name)) { IsBackground = true }.Start();
            accepting.Wait(Patience);
            _channel = new GuardChannel(server, changed, test._log);
            return this;
        }

        public bool TryReceive(out GuardMessage message) => _channel!.TryReceive(out message);

        public void Send(GuardMessage message) => _channel!.Send(message);

        public void Leave() => _channel!.Dispose();

        public void Terminate()
        {
        }

        public void Dispose() => Leave();

        private void Run(string name)
        {
            using var app = new WatchedProcess(test._app.Id);
            var pipe = GuardPipe.Connect(name, Environment.ProcessId, Patience);
            var received = new AutoResetEvent(false);
            using var channel = new GuardChannel(pipe, () => received.Set(), test._log);
            var watch = new AppWatch(time, () => test._isSessionLocked);
            new GuardianHost(app, channel, received, watch, time, Lock, test._log).Run();
            Ended.Set();
        }

        private int Lock()
        {
            Interlocked.Increment(ref test._requests);
            test._isSessionLocked |= !test._locksAreIgnored;
            return 0;
        }
    }
}
