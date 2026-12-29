using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace WinLock.Domain;

/// <summary>The only phone allowed to unlock this PC.</summary>
public sealed class PairedPhone
{
    public const int MaxNameLength = 64;

    private readonly byte[] _publicKey;
    private readonly byte[] _keyId;

    private PairedPhone(byte[] publicKey, string name)
    {
        _publicKey = publicKey;
        _keyId = SHA256.HashData(publicKey);
        Name = name;
    }

    public string Name { get; }

    /// <summary>Public key, SPKI DER.</summary>
    public ReadOnlySpan<byte> PublicKey => _publicKey;

    /// <summary>SHA-256 of <see cref="PublicKey"/>.</summary>
    public ReadOnlySpan<byte> KeyId => _keyId;

    /// <summary>Both values come from the phone: the name is bounded because the PC displays it.</summary>
    public static bool TryCreate(ReadOnlySpan<byte> publicKey, string? name, [NotNullWhen(true)] out PairedPhone? phone)
    {
        var valid = !publicKey.IsEmpty
            && !string.IsNullOrWhiteSpace(name)
            && name.Length <= MaxNameLength
            && !name.Any(char.IsControl);
        phone = valid ? new PairedPhone(publicKey.ToArray(), name!) : null;
        return valid;
    }
}
