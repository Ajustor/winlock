using WinLock.Application.Protocol;

namespace WinLock.Application.Pairing;

/// <summary>Only <see cref="Paired"/> means that the phone was stored; it is not the default value.</summary>
public enum PairingOutcome
{
    /// <summary>The configuration is corrupt or inaccessible.</summary>
    StoreUnavailable,
    NonceUsed,
    NonceExpired,
    TooManyFailures,

    /// <summary>The window is closed, expired or used by another request.</summary>
    WindowClosed,

    /// <summary>The phone name or the key is unusable.</summary>
    InvalidPhone,
    InvalidSignature,

    /// <summary>The PC user did not confirm.</summary>
    Rejected,
    Paired,
}

public static class PairingOutcomeExtensions
{
    public static ResultMessage ToResult(this PairingOutcome outcome) => new(outcome switch
    {
        PairingOutcome.Paired => ResultReason.None,
        PairingOutcome.NonceUsed => ResultReason.NonceUsed,
        PairingOutcome.NonceExpired => ResultReason.NonceExpired,
        PairingOutcome.TooManyFailures => ResultReason.TooManyFailures,
        PairingOutcome.WindowClosed => ResultReason.PairingClosed,
        PairingOutcome.InvalidPhone => ResultReason.MalformedMessage,
        PairingOutcome.InvalidSignature => ResultReason.InvalidSignature,
        PairingOutcome.Rejected => ResultReason.PairingRejected,
        _ => ResultReason.InternalError,
    });
}
