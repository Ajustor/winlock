using WinLock.Application.Guarding;
using WinLock.Domain;
using WinLock.Infrastructure.Guarding;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Guarding;

/// <summary>The guardian is simulated, and the steps of the watch are run by hand.</summary>
public sealed class GuardianLinkTests : IDisposable
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly MemoryLog _log = new();
    private readonly FakeLauncher _launcher = new();
    private readonly List<string> _failures = [];
    private readonly GuardianLink _link;
    private bool _isFrozen;
    private int _unavailable;

    public GuardianLinkTests()
    {
        _link = new GuardianLink(_launcher, _time, _log, Patience);
        _link.Failed += _failures.Add;
        _link.Unavailable += () => _unavailable++;
        _link.SetResponders([new Responder("app", answer =>
        {
            if (!_isFrozen)
            {
                answer();
            }
        })]);
    }

    private FakeGuardian Guardian => _launcher.Guardians[^1];

    public void Dispose() => _link.Dispose();

    [Fact]
    public async Task ArmingReturnsOnceTheGuardianHasConfirmed()
    {
        Connect();
        Guardian.IsMute = true;

        var arming = Task.Run(_link.Arm, TestContext.Current.CancellationToken);
        Assert.True(TickUntil(() => Guardian.Last.IsArmed));
        Assert.False(arming.IsCompleted);

        // An older state repeated by the guardian confirms nothing.
        Guardian.Say(new GuardMessage(0, false));
        _link.Tick();
        Assert.False(arming.IsCompleted);

        Guardian.IsMute = false;
        Guardian.Say(Guardian.Last);
        _link.Tick();
        await arming.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ALockAskedBeforeTheFirstGuardianStartsWaitsForIt()
    {
        _launcher.ConnectsAtOnce = true;
        var arming = Task.Run(() =>
        {
            _link.Start([]);
            _link.Arm();
        }, TestContext.Current.CancellationToken);

        await arming.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Empty(_failures);
    }

    [Fact]
    public void ArmingFailsAtOnceIfNoGuardianCanStart()
    {
        _launcher.Error = new FileNotFoundException("missing");
        _link.Tick();

        Assert.Throws<InvalidOperationException>(_link.Arm);
        Assert.Equal(1, _unavailable);
        _link.Disarm();
    }

    [Fact]
    public async Task ArmingFailsIfTheGuardianDiesMeanwhile()
    {
        Connect();
        Guardian.IsMute = true;
        var arming = Task.Run(_link.Arm, TestContext.Current.CancellationToken);
        Assert.True(TickUntil(() => Guardian.Last.IsArmed));

        Guardian.HasExited = true;
        _link.Tick();

        await Assert.ThrowsAsync<InvalidOperationException>(() => arming.WaitAsync(Patience, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ArmingFailsIfTheGuardianIsSilent()
    {
        using var link = new GuardianLink(_launcher, _time, _log, TimeSpan.FromMilliseconds(20));
        link.Tick();
        Guardian.IsConnected = true;
        Guardian.IsMute = true;
        link.Tick();

        Assert.Throws<TimeoutException>(link.Arm);
    }

    [Fact]
    public async Task DeathWhileArmedIsReportedOnceWithoutWaiting()
    {
        await ArmAsync();

        Guardian.HasExited = true;
        _link.Tick();
        Run(TimeSpan.FromMinutes(2));

        Assert.Single(_failures);
        Assert.Single(_launcher.Guardians);
    }

    [Fact]
    public async Task AGuardianLostWhileArmedIsReplacedAfterTheUnlock()
    {
        await ArmAsync();
        Guardian.HasExited = true;
        _link.Tick();

        _link.Disarm();
        Run(TimeSpan.FromSeconds(2));

        Assert.Equal(2, _launcher.Guardians.Count);
        Connect();
        await ArmAsync();
    }

    [Fact]
    public async Task SilenceWhileArmedIsReportedOnceAndTheGuardianIsKept()
    {
        await ArmAsync();
        Guardian.IsMute = true;

        Run(SilenceDetector.Limit - (2 * Step));
        Assert.Empty(_failures);
        Run(TimeSpan.FromSeconds(10));

        Assert.Single(_failures);
        Assert.False(Guardian.IsTerminated);
    }

    [Fact]
    public async Task SleepIsNotASilence()
    {
        await ArmAsync();
        Run(TimeSpan.FromSeconds(2));
        Guardian.IsMute = true;

        _time.Advance(TimeSpan.FromHours(8));
        _link.Tick();
        Run(TimeSpan.FromSeconds(1));
        Guardian.IsMute = false;
        Run(TimeSpan.FromSeconds(10));

        Assert.Empty(_failures);
    }

    [Fact]
    public async Task AClosedChannelWhileArmedIsReportedAtOnce()
    {
        await ArmAsync();

        Guardian.IsClosed = true;
        _link.Tick();
        _link.Tick();

        Assert.Single(_failures);
        Assert.False(Guardian.IsTerminated);
    }

    [Fact]
    public async Task AFrozenApplicationNoLongerBeats()
    {
        await ArmAsync();
        Run(TimeSpan.FromSeconds(5));
        Assert.InRange(Guardian.SentCount, 5, 8);

        _isFrozen = true;
        Run(TimeSpan.FromSeconds(2));
        var sent = Guardian.SentCount;
        Run(TimeSpan.FromSeconds(5));

        Assert.Equal(sent, Guardian.SentCount);
        Assert.Single(_log.Messages, message => message.Contains("waiting for: app", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("death")]
    [InlineData("silence")]
    [InlineData("closed")]
    [InlineData("connection")]
    public void WhileUnlockedALostGuardianIsReplacedWithoutAnAnomaly(string loss)
    {
        _link.Tick();
        var first = Guardian;
        first.IsConnected = loss != "connection";
        _launcher.ConnectsAtOnce = true;
        Run(TimeSpan.FromSeconds(1));

        switch (loss)
        {
            case "death":
                first.HasExited = true;
                break;
            case "silence":
                first.IsMute = true;
                break;
            case "closed":
                first.IsClosed = true;
                break;
            default:
                break;
        }

        Run(TimeSpan.FromSeconds(12));

        Assert.True(_launcher.Guardians.Count > 1);
        Assert.Empty(_failures);
        Assert.Equal(loss != "death", first.IsTerminated);
        Assert.True(first.IsDisposed);
        Assert.Equal(loss == "connection" ? 1 : 0, _unavailable);
    }

    [Fact]
    public void RestartsAreMoreAndMoreSpaced()
    {
        _launcher.Error = new FileNotFoundException("missing");

        Run(TimeSpan.FromMinutes(10));

        // 1, 2, 4, 8, 16, 32 s, then once a minute.
        Assert.InRange(_launcher.Attempts, 12, 18);
        Assert.Equal(1, _unavailable);
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task DisarmingIsConfirmedAndSilencesTheLosses()
    {
        await ArmAsync();

        var disarming = Task.Run(_link.Disarm, TestContext.Current.CancellationToken);
        Assert.True(TickUntil(() => disarming.IsCompleted));
        await disarming;
        Assert.False(Guardian.Last.IsArmed);

        Guardian.HasExited = true;
        Run(TimeSpan.FromSeconds(1));
        Assert.Empty(_failures);
    }

    [Fact]
    public void QuittingLeavesTheGuardianAndEndsItIfItStays()
    {
        Connect();

        _link.Dispose();

        Assert.True(Guardian.HasLeft);
        Assert.True(Guardian.IsTerminated);
    }

    [Fact]
    public async Task QuittingNeverEndsAnArmedGuardian()
    {
        await ArmAsync();

        _link.Dispose();

        Assert.True(Guardian.HasLeft);
        Assert.False(Guardian.IsTerminated);
    }

    private void Connect()
    {
        _link.Tick();
        Guardian.IsConnected = true;
        _link.Tick();
    }

    private async Task ArmAsync()
    {
        if (_launcher.Guardians.Count == 0)
        {
            Connect();
        }

        var arming = Task.Run(_link.Arm, TestContext.Current.CancellationToken);
        Assert.True(TickUntil(() => arming.IsCompleted));
        await arming;
    }

    private bool TickUntil(Func<bool> condition) => SpinWait.SpinUntil(
        () =>
        {
            _link.Tick();
            return condition();
        },
        Patience);

    private void Run(TimeSpan duration)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += Step)
        {
            _time.Advance(Step);
            _link.Tick();
        }
    }

    private sealed class FakeLauncher : IGuardianLauncher
    {
        public List<FakeGuardian> Guardians { get; } = [];

        public Exception? Error { get; set; }

        public bool ConnectsAtOnce { get; set; }

        public int Attempts { get; private set; }

        public IGuardianPeer Launch(Action changed)
        {
            Attempts++;
            if (Error is { } error)
            {
                throw error;
            }

            Guardians.Add(new FakeGuardian { IsConnected = ConnectsAtOnce });
            return Guardians[^1];
        }
    }

    /// <summary>Repeats at once what it is told, unless mute.</summary>
    private sealed class FakeGuardian : IGuardianPeer
    {
        private readonly Queue<GuardMessage> _said = [];

        public bool IsConnected { get; set; }

        public bool IsClosed { get; set; }

        public bool HasExited { get; set; }

        public bool IsMute { get; set; }

        public bool IsTerminated { get; private set; }

        public bool IsDisposed { get; private set; }

        public bool HasLeft { get; private set; }

        public int SentCount { get; private set; }

        public GuardMessage Last { get; private set; }

        public void Say(GuardMessage message) => _said.Enqueue(message);

        public bool TryReceive(out GuardMessage message) => _said.TryDequeue(out message);

        public void Send(GuardMessage message)
        {
            SentCount++;
            Last = message;
            if (!IsMute)
            {
                Say(message);
            }
        }

        public void Terminate() => IsTerminated = true;

        public void Leave() => HasLeft = true;

        public void Dispose() => IsDisposed = true;
    }
}
