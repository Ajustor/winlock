namespace WinLock.Application.Ports;

public interface ISignatureVerifier
{
    /// <summary>
    /// Checks an ECDSA P-256 / SHA-256 signature. The key and the signature are untrusted: anything
    /// malformed returns false, it never throws.
    /// </summary>
    /// <param name="publicKey">SPKI DER.</param>
    /// <param name="payload">Signed bytes, not hashed.</param>
    /// <param name="signature">DER.</param>
    bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> signature);

    /// <summary>
    /// Whether <see cref="Verify"/> could accept a signature by this key. To ask before storing a key that
    /// has signed nothing yet. Never throws.
    /// </summary>
    /// <param name="publicKey">SPKI DER, untrusted.</param>
    bool IsUsable(ReadOnlySpan<byte> publicKey);
}
