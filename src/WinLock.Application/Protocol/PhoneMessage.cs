using System.Text.Json.Serialization;

namespace WinLock.Application.Protocol;

/// <summary>Message sent by the phone. Decoded, but its content is still untrusted.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(UnlockMessage), "unlock")]
[JsonDerivedType(typeof(LockMessage), "lock")]
[JsonDerivedType(typeof(PairMessage), "pair")]
public abstract record PhoneMessage;

public sealed record UnlockMessage(byte[] KeyId, byte[] Signature) : PhoneMessage;

/// <param name="KeyId">Of the key that only locks.</param>
/// <param name="Signature">By that key.</param>
public sealed record LockMessage(byte[] KeyId, byte[] Signature) : PhoneMessage;

public sealed record PairMessage(byte[] PublicKey, byte[] LockPublicKey, string PhoneName, byte[] Signature) : PhoneMessage;
