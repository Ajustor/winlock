using WinLock.Application.Protocol;

namespace WinLock.Application.Locking;

/// <summary>Only <see cref="Accepted"/> allows locking; it is not the default value.</summary>
public enum PhoneLockOutcome
{
    /// <summary>The configuration is corrupt or inaccessible.</summary>
    StoreUnavailable,
    NonceUsed,
    NonceExpired,
    NotPaired,

    /// <summary>Not the lock key of the phone, or the phone was paired without one.</summary>
    UnknownKey,
    InvalidSignature,
    Accepted,
}

public static class PhoneLockOutcomeExtensions
{
    public static ResultMessage ToResult(this PhoneLockOutcome outcome) => new(outcome switch
    {
        PhoneLockOutcome.Accepted => ResultReason.None,
        PhoneLockOutcome.NonceUsed => ResultReason.NonceUsed,
        PhoneLockOutcome.NonceExpired => ResultReason.NonceExpired,
        PhoneLockOutcome.NotPaired => ResultReason.NotPaired,
        PhoneLockOutcome.UnknownKey => ResultReason.UnknownKey,
        PhoneLockOutcome.InvalidSignature => ResultReason.InvalidSignature,
        _ => ResultReason.InternalError,
    });
}
