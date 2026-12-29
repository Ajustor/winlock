using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace WinLock.Infrastructure.Cryptography;

internal static class P256PublicKey
{
    private const int CoordinatesLength = 64;

    // SPKI header of a P-256 key (named curve), then 0x04 (uncompressed point). Comparing it rejects
    // other curves, explicit curve parameters and alternative encodings, which would change the keyId.
    private static ReadOnlySpan<byte> Header =>
    [
        0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x02, 0x01,
        0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00,
        0x04,
    ];

    public static bool TryImport(ReadOnlySpan<byte> spki, [NotNullWhen(true)] out ECDsa? key)
    {
        key = null;
        if (spki.Length != Header.Length + CoordinatesLength || !spki.StartsWith(Header))
        {
            return false;
        }

        var candidate = ECDsa.Create();
        try
        {
            candidate.ImportSubjectPublicKeyInfo(spki, out _);
            key = candidate;
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            // Windows reports a point that is not on the curve as an unsupported platform.
            candidate.Dispose();
            return false;
        }
    }
}
