using System.Security.Cryptography;

namespace WinLock.Domain;

/// <summary>Random identifier of this PC, created once and bound into every signature.</summary>
public sealed class PcId
{
    public const int Length = 16;

    private readonly byte[] _bytes;

    public PcId(ReadOnlySpan<byte> bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(bytes.Length, Length);
        _bytes = bytes.ToArray();
    }

    public ReadOnlySpan<byte> Bytes => _bytes;

    public static PcId Create() => new(RandomNumberGenerator.GetBytes(Length));
}
