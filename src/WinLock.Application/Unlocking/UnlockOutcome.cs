using WinLock.Application.Protocol;

namespace WinLock.Application.Unlocking;

/// <summary>Only <see cref="Accepted"/> allows unlocking; it is not the default value.</summary>
public enum UnlockOutcome
{
    /// <summary>The configuration is corrupt or inaccessible.</summary>
    StoreUnavailable,
    NonceUsed,
    NonceExpired,
    TooManyFailures,
    NotPaired,
    UnknownKey,
    InvalidSignature,
    Accepted,
}

public static class UnlockOutcomeExtensions
{
    public static ResultMessage ToResult(this UnlockOutcome outcome) => new(outcome switch
    {
        UnlockOutcome.Accepted => ResultReason.None,
        UnlockOutcome.NonceUsed => ResultReason.NonceUsed,
        UnlockOutcome.NonceExpired => ResultReason.NonceExpired,
        UnlockOutcome.TooManyFailures => ResultReason.TooManyFailures,
        UnlockOutcome.NotPaired => ResultReason.NotPaired,
        UnlockOutcome.UnknownKey => ResultReason.UnknownKey,
        UnlockOutcome.InvalidSignature => ResultReason.InvalidSignature,
        _ => ResultReason.InternalError,
    });
}
