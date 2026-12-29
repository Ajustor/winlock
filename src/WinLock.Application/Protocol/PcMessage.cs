using System.Text.Json.Serialization;
using WinLock.Domain;

namespace WinLock.Application.Protocol;

/// <summary>Message sent by the PC.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(HelloMessage), "hello")]
[JsonDerivedType(typeof(ResultMessage), "result")]
public abstract record PcMessage;

public sealed record HelloMessage(int Version, byte[] PcId, string PcName, PcLockState State, byte[] Nonce) : PcMessage
{
    public const int CurrentVersion = 1;

    public static HelloMessage Create(PcId pcId, string pcName, PcLockState state, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(pcId);
        ArgumentNullException.ThrowIfNull(nonce);
        return new HelloMessage(CurrentVersion, pcId.Bytes.ToArray(), pcName, state, nonce.Bytes.ToArray());
    }
}

public sealed record ResultMessage(ResultReason Reason) : PcMessage
{
    /// <summary>Derived from the reason, so that a refusal can never be sent as a success.</summary>
    [JsonPropertyOrder(-1)]
    public bool Ok => Reason == ResultReason.None;
}

public enum PcLockState
{
    Locked,
    Unlocked,
    WindowsLocked,
}

/// <summary>Values of the <c>reason</c> field. The default value is not the success.</summary>
public enum ResultReason
{
    InternalError,
    None,
    MalformedMessage,
    NonceExpired,
    NonceUsed,
    TooManyFailures,
    NotPaired,
    UnknownKey,
    InvalidSignature,

    /// <summary>Valid signature, but nothing to unlock, or Windows waits for the PIN.</summary>
    NotLocked,
    PairingClosed,
    PairingRejected,
}
