using System.Text.Json.Serialization;

namespace WinLock.Application.Protocol;

/// <summary>Message sent by the phone. Decoded, but its content is still untrusted.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(UnlockMessage), "unlock")]
[JsonDerivedType(typeof(PairMessage), "pair")]
public abstract record PhoneMessage;

public sealed record UnlockMessage(byte[] KeyId, byte[] Signature) : PhoneMessage;

public sealed record PairMessage(byte[] PublicKey, string PhoneName, byte[] Signature) : PhoneMessage;
