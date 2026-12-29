using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace WinLock.Domain;

/// <summary>
/// The only phone allowed to unlock or lock this PC. Immutable: a new pairing replaces its keys and its
/// address together.
/// </summary>
public sealed class PairedPhone
{
    public const int MaxNameLength = 64;

    private readonly byte[] _publicKey;
    private readonly byte[] _keyId;
    private readonly byte[] _lockPublicKey;
    private readonly byte[] _lockKeyId;

    private PairedPhone(byte[] publicKey, byte[] lockPublicKey, string name, BluetoothAddress? address)
    {
        _publicKey = publicKey;
        _keyId = SHA256.HashData(publicKey);
        _lockPublicKey = lockPublicKey;
        _lockKeyId = lockPublicKey.Length == 0 ? [] : SHA256.HashData(lockPublicKey);
        Name = name;
        Address = address;
    }

    public string Name { get; }

    /// <summary>Public key that unlocks, SPKI DER.</summary>
    public ReadOnlySpan<byte> PublicKey => _publicKey;

    /// <summary>SHA-256 of <see cref="PublicKey"/>.</summary>
    public ReadOnlySpan<byte> KeyId => _keyId;

    /// <summary>False for a phone paired with the version 1 of the protocol.</summary>
    public bool CanLock => _lockPublicKey.Length > 0;

    /// <summary>Public key that only locks, SPKI DER. Empty unless <see cref="CanLock"/>.</summary>
    public ReadOnlySpan<byte> LockPublicKey => _lockPublicKey;

    /// <summary>SHA-256 of <see cref="LockPublicKey"/>. Empty unless <see cref="CanLock"/>.</summary>
    public ReadOnlySpan<byte> LockKeyId => _lockKeyId;

    /// <summary>Null until the phone has proved its key on a connection.</summary>
    public BluetoothAddress? Address { get; }

    /// <summary>
    /// The name and the keys come from the phone: the name is bounded because the PC displays it, and one
    /// key must not serve for both uses.
    /// </summary>
    /// <param name="publicKey">Unlocks.</param>
    /// <param name="name">Displayed.</param>
    /// <param name="phone">Set on success.</param>
    /// <param name="lockPublicKey">Locks; empty if the phone has none.</param>
    /// <param name="address">Null if it is not known yet.</param>
    public static bool TryCreate(
        ReadOnlySpan<byte> publicKey,
        string? name,
        [NotNullWhen(true)] out PairedPhone? phone,
        ReadOnlySpan<byte> lockPublicKey = default,
        BluetoothAddress? address = null)
    {
        var valid = !publicKey.IsEmpty
            && !publicKey.SequenceEqual(lockPublicKey)
            && !string.IsNullOrWhiteSpace(name)
            && name.Length <= MaxNameLength
            && !name.Any(char.IsControl);
        phone = valid ? new PairedPhone(publicKey.ToArray(), lockPublicKey.ToArray(), name!, address) : null;
        return valid;
    }

    /// <summary>Whether one of the two keys of this phone has this identifier.</summary>
    public bool Owns(ReadOnlySpan<byte> keyId) =>
        keyId.SequenceEqual(_keyId) || (CanLock && keyId.SequenceEqual(_lockKeyId));

    /// <summary>Whether a key of the other phone would change its use with this one.</summary>
    public bool SwapsKeysOf(PairedPhone other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return PublicKey.SequenceEqual(other.LockPublicKey) || LockPublicKey.SequenceEqual(other.PublicKey);
    }

    public PairedPhone WithAddress(BluetoothAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return new PairedPhone(_publicKey, _lockPublicKey, Name, address);
    }
}
