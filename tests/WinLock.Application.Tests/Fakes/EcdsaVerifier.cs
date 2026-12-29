using System.Security.Cryptography;
using WinLock.Application.Ports;

namespace WinLock.Application.Tests.Fakes;

/// <summary>Checks real signatures: with a random nonce, no expected value is known in advance.</summary>
internal sealed class EcdsaVerifier : ISignatureVerifier
{
    /// <summary>Runs before the check.</summary>
    public Action? DuringVerify { get; set; }

    public bool IsUsable(ReadOnlySpan<byte> publicKey) => publicKey.Length == 91;

    public bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> signature)
    {
        DuringVerify?.Invoke();
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        return key.VerifyData(payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }
}
