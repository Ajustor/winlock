namespace WinLock.Domain;

public enum LockState
{
    /// <summary>Black screen shown, physical input blocked. The phone unlocks.</summary>
    Locked,
    Unlocked,

    /// <summary>The real Windows lock protects the session, or has been requested. Only Windows unlocks.</summary>
    WindowsLocked,
}

public enum LockEvent
{
    /// <summary>The PC user or the phone asked for the lock, or the phone was lost.</summary>
    LockRequested,

    /// <summary>The signature of the paired phone was accepted.</summary>
    PhoneAccepted,

    /// <summary>The black screen or the input blocking can no longer be trusted.</summary>
    AnomalyDetected,

    /// <summary>Windows reported that the session is locked.</summary>
    WindowsLockConfirmed,

    /// <summary>Windows reported that the session was unlocked, with a PIN or biometrics.</summary>
    WindowsUnlocked,
}

/// <summary>State machine of the lock. Immutable: <see cref="On"/> returns the next status.</summary>
public sealed record LockStatus
{
    public static readonly LockStatus Unlocked = new(LockState.Unlocked, false);

    public static readonly LockStatus Locked = new(LockState.Locked, false);

    /// <summary>The Windows lock was requested but nothing proves it yet: only the black screen protects.</summary>
    public static readonly LockStatus WindowsLockPending = new(LockState.WindowsLocked, true);

    public static readonly LockStatus WindowsLocked = new(LockState.WindowsLocked, false);

    private LockStatus(LockState state, bool isAwaitingWindows)
    {
        State = state;
        IsAwaitingWindows = isAwaitingWindows;
    }

    public LockState State { get; }

    /// <summary>True until Windows confirms the lock it was asked for.</summary>
    public bool IsAwaitingWindows { get; }

    /// <summary>Returns the next status, or this one if the event means nothing here.</summary>
    public LockStatus On(LockEvent lockEvent) => (State, lockEvent) switch
    {
        (LockState.Unlocked, LockEvent.LockRequested) => Locked,
        (LockState.Locked, LockEvent.PhoneAccepted) => Unlocked,
        (LockState.Locked, LockEvent.AnomalyDetected) => WindowsLockPending,

        // Whoever asked for it, including from Unlocked (Win+L): the session is protected.
        (_, LockEvent.WindowsLockConfirmed) => WindowsLocked,

        // Only after a confirmed lock. Otherwise the notification is not about our request, and
        // releasing would uncover the session.
        (LockState.WindowsLocked, LockEvent.WindowsUnlocked) when !IsAwaitingWindows => Unlocked,
        _ => this,
    };
}
