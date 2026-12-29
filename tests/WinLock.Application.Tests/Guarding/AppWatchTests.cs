using WinLock.Application.Guarding;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Guarding;

public class AppWatchTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);

    private readonly FakeTimeProvider _time = new();
    private readonly AppWatch _watch;
    private bool _isSessionLocked;

    public AppWatchTests() => _watch = new AppWatch(_time, () => _isSessionLocked);

    [Fact]
    public void NothingHappensWhileNotArmed()
    {
        _watch.OnBeat(isArmed: false);

        Assert.All(Run(TimeSpan.FromMinutes(1)), action => Assert.Equal(GuardAction.None, action));
        _watch.OnAppExited();
        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    [Fact]
    public void AnApplicationThatLeavesWithoutBeingArmedEndsTheGuard()
    {
        _watch.OnChannelClosed();

        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    [Fact]
    public void DeathWhileArmedLocksAtOnceUntilWindowsConfirms()
    {
        _watch.OnBeat(isArmed: true);
        Assert.Equal(GuardAction.None, _watch.Decide());

        _watch.OnAppExited();
        Assert.Equal(GuardAction.LockWindows, _watch.Decide());
        Assert.Equal(GuardAction.None, _watch.Decide());

        _time.Advance(AppWatch.LockRetryPeriod - TimeSpan.FromMilliseconds(1));
        Assert.Equal(GuardAction.None, _watch.Decide());
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(GuardAction.LockWindows, _watch.Decide());

        _isSessionLocked = true;
        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    [Fact]
    public void DeathWhileWindowsIsAlreadyLockedLocksNothing()
    {
        _watch.OnBeat(isArmed: true);
        _isSessionLocked = true;
        _watch.OnAppExited();

        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    [Fact]
    public void SilenceLocksAfterThreeSecondsThenEndsTheFrozenApplication()
    {
        _watch.OnBeat(isArmed: true);

        Assert.All(Run(TimeSpan.FromSeconds(2.75)), action => Assert.Equal(GuardAction.None, action));
        Assert.Equal([GuardAction.LockWindows, GuardAction.None, GuardAction.LockWindows], Run(3 * Step));

        _isSessionLocked = true;
        Assert.DoesNotContain(GuardAction.LockWindows, Run(TimeSpan.FromSeconds(1.25)));

        // The user may be faster than the guardian: no second lock after the PIN.
        _isSessionLocked = false;
        Assert.Equal([GuardAction.EndApp, GuardAction.EndApp], Run(2 * Step));
        _watch.OnAppExited();
        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    [Fact]
    public void AFrozenApplicationIsNeverEndedBeforeWindowsConfirms()
    {
        _watch.OnBeat(isArmed: true);

        Assert.DoesNotContain(GuardAction.EndApp, Run(TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void AnApplicationThatWasOnlySlowIsKept()
    {
        _watch.OnBeat(isArmed: true);
        Run(TimeSpan.FromSeconds(3));
        _isSessionLocked = true;
        Run(TimeSpan.FromSeconds(1));

        _watch.OnBeat(isArmed: true);
        Assert.All(Run(TimeSpan.FromSeconds(2.75)), action => Assert.Equal(GuardAction.None, action));

        _isSessionLocked = false;
        _watch.OnBeat(isArmed: false);
        Assert.All(Run(TimeSpan.FromSeconds(10)), action => Assert.Equal(GuardAction.None, action));
    }

    [Fact]
    public void ARecoveredApplicationIsWatchedAgain()
    {
        _watch.OnBeat(isArmed: true);
        Run(TimeSpan.FromSeconds(3));
        _isSessionLocked = true;
        Run(Step);
        _isSessionLocked = false;
        _watch.OnBeat(isArmed: true);

        _watch.OnAppExited();

        Assert.Equal(GuardAction.LockWindows, _watch.Decide());
    }

    [Fact]
    public void AClosedChannelWhileArmedIsASilenceNotAnEnd()
    {
        _watch.OnBeat(isArmed: true);
        _watch.OnChannelClosed();

        Assert.All(Run(TimeSpan.FromSeconds(2.75)), action => Assert.Equal(GuardAction.None, action));
        Assert.Equal(GuardAction.LockWindows, Assert.Single(Run(Step)));
    }

    [Fact]
    public void SleepDoesNotLock()
    {
        _watch.OnBeat(isArmed: true);
        Run(TimeSpan.FromSeconds(1));

        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(GuardAction.None, _watch.Decide());
        _watch.OnBeat(isArmed: true);
        Assert.All(Run(TimeSpan.FromSeconds(2.75)), action => Assert.Equal(GuardAction.None, action));
    }

    [Fact]
    public void DeathJustAfterAnUnlockLocksNothing()
    {
        _watch.OnBeat(isArmed: true);
        _watch.OnBeat(isArmed: false);
        _watch.OnAppExited();

        Assert.Equal(GuardAction.Exit, _watch.Decide());
    }

    private List<GuardAction> Run(TimeSpan duration)
    {
        var actions = new List<GuardAction>();
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += Step)
        {
            _time.Advance(Step);
            actions.Add(_watch.Decide());
        }

        return actions;
    }
}
