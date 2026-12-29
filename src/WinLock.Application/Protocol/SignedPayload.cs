using WinLock.Domain;

namespace WinLock.Application.Protocol;

/// <summary>
/// Bytes signed by the phone. The prefix separates the two uses: a signature made for one is never
/// valid for the other.
/// </summary>
public static class SignedPayload
{
    public static byte[] ForUnlock(PcId pcId, Nonce nonce) => Build("WinLock-unlock-v1"u8, pcId, nonce);

    public static byte[] ForPairing(PcId pcId, Nonce nonce) => Build("WinLock-pair-v1"u8, pcId, nonce);

    private static byte[] Build(ReadOnlySpan<byte> prefix, PcId pcId, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(pcId);
        ArgumentNullException.ThrowIfNull(nonce);
        return [.. prefix, .. pcId.Bytes, .. nonce.Bytes];
    }
}
