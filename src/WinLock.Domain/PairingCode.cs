using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace WinLock.Domain;

/// <summary>6-digit code shown on both screens so the user can check that they talk to each other.</summary>
public static class PairingCode
{
    public static string Derive(
        ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> lockPublicKey, PcId pcId, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(pcId);
        ArgumentNullException.ThrowIfNull(nonce);

        byte[] input = [.. publicKey, .. lockPublicKey, .. pcId.Bytes, .. nonce.Bytes];
        var code = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(input)) % 1_000_000;
        return code.ToString("D6", CultureInfo.InvariantCulture);
    }
}
