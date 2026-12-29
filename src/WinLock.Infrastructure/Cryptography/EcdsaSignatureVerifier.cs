using System.Security.Cryptography;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Cryptography;

public sealed class EcdsaSignatureVerifier : ISignatureVerifier
{
    public bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> signature)
    {
        if (!P256PublicKey.TryImport(publicKey, out var key))
        {
            return false;
        }

        using (key)
        {
            try
            {
                return key.VerifyData(
                    payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            }
            catch (CryptographicException)
            {
                return false;
            }
        }
    }
}
