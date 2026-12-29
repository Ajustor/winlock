using Xunit;

namespace WinLock.Domain.Tests;

public class LockStatusTests
{
    private static readonly LockStatus U = LockStatus.Unlocked;
    private static readonly LockStatus L = LockStatus.Locked;
    private static readonly LockStatus P = LockStatus.WindowsLockPending;
    private static readonly LockStatus W = LockStatus.WindowsLocked;

    // Every status and every event: a new one without its row fails EveryCaseIsListed.
    private static readonly (LockStatus From, LockEvent Event, LockStatus To)[] Table =
    [
        (U, LockEvent.LockRequested, L),
        (U, LockEvent.PhoneAccepted, U),
        (U, LockEvent.AnomalyDetected, U),
        (U, LockEvent.WindowsLockConfirmed, W),
        (U, LockEvent.WindowsUnlocked, U),

        (L, LockEvent.LockRequested, L),
        (L, LockEvent.PhoneAccepted, U),
        (L, LockEvent.AnomalyDetected, P),
        (L, LockEvent.WindowsLockConfirmed, W),
        (L, LockEvent.WindowsUnlocked, L),

        (P, LockEvent.LockRequested, P),
        (P, LockEvent.PhoneAccepted, P),
        (P, LockEvent.AnomalyDetected, P),
        (P, LockEvent.WindowsLockConfirmed, W),
        (P, LockEvent.WindowsUnlocked, P),

        (W, LockEvent.LockRequested, W),
        (W, LockEvent.PhoneAccepted, W),
        (W, LockEvent.AnomalyDetected, W),
        (W, LockEvent.WindowsLockConfirmed, W),
        (W, LockEvent.WindowsUnlocked, U),
    ];

    [Fact]
    public void EveryTransitionIsTheExpectedOne() =>
        Assert.All(Table, row => Assert.Equal(row.To, row.From.On(row.Event)));

    [Fact]
    public void EveryCaseIsListed()
    {
        LockStatus[] statuses = [U, L, P, W];
        var expected = statuses.SelectMany(status => Enum.GetValues<LockEvent>().Select(item => (status, item)));

        Assert.Equal(expected.ToHashSet(), Table.Select(row => (row.From, row.Event)).ToHashSet());
    }

    [Fact]
    public void StatusesExposeTheStatesOfTheSpec()
    {
        Assert.Equal((LockState.Unlocked, false), (U.State, U.IsAwaitingWindows));
        Assert.Equal((LockState.Locked, false), (L.State, L.IsAwaitingWindows));
        Assert.Equal((LockState.WindowsLocked, true), (P.State, P.IsAwaitingWindows));
        Assert.Equal((LockState.WindowsLocked, false), (W.State, W.IsAwaitingWindows));
    }

    [Fact]
    public void DefaultStateIsNotUnlocked() => Assert.NotEqual(LockState.Unlocked, default);

    [Fact]
    public void OnlyThePhoneOrWindowsLeadsToUnlocked()
    {
        var releases = Table.Where(row => row.From != U && row.To == U).Select(row => (row.From, row.Event));

        Assert.Equal([(L, LockEvent.PhoneAccepted), (W, LockEvent.WindowsUnlocked)], releases);
    }
}
