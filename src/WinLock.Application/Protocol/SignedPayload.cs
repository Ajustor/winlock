using WinLock.Domain;

namespace WinLock.Application.Protocol;

/// <summary>
/// Bytes signed by the phone. The prefix separates the uses: a signature made for one is never
/// valid for another.
/// </summary>
public static class SignedPayload
{
    public static byte[] ForUnlock(PcId pcId, Nonce nonce) => Build("WinLock-unlock-v1"u8, pcId, nonce);

    /// <summary>Signed by the key that only locks.</summary>
    public static byte[] ForLock(PcId pcId, Nonce nonce) => Build("WinLock-lock-v1"u8, pcId, nonce);

    /// <summary>Signed by the key that unlocks, which vouches for the other one.</summary>
    public static byte[] ForPairing(ReadOnlySpan<byte> lockPublicKey, PcId pcId, Nonce nonce) =>
        Build([.. "WinLock-pair-v2"u8, .. lockPublicKey], pcId, nonce);

    private static byte[] Build(ReadOnlySpan<byte> prefix, PcId pcId, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(pcId);
        ArgumentNullException.ThrowIfNull(nonce);
        return [.. prefix, .. pcId.Bytes, .. nonce.Bytes];
    }
}
