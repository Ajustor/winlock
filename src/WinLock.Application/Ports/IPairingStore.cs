using WinLock.Domain;

namespace WinLock.Application.Ports;

public interface IPairingStore
{
    /// <summary>Reads the configuration, creating it with a new <see cref="PcId"/> on first use.</summary>
    /// <exception cref="PairingStoreException">
    /// The configuration is corrupt or inaccessible. It is left untouched.
    /// </exception>
    PairingState Load();

    /// <summary>Replaces the paired phone and keeps the <see cref="PcId"/>.</summary>
    /// <exception cref="PairingStoreException">
    /// The configuration is corrupt or inaccessible. It is left untouched.
    /// </exception>
    void SavePhone(PairedPhone phone);

    /// <summary>
    /// Keeps the address of the paired phone if it has none yet. Does nothing if the phone that owns this
    /// key was replaced in the meantime.
    /// </summary>
    /// <param name="keyId">Key whose signature was accepted on the connection from that address.</param>
    /// <param name="address">Never log it.</param>
    /// <exception cref="PairingStoreException">
    /// The configuration is corrupt or inaccessible. It is left untouched.
    /// </exception>
    void SaveAddress(ReadOnlyMemory<byte> keyId, BluetoothAddress address);

    /// <summary>Saves <see cref="PairingState.LocksWhenPhoneLeaves"/> and changes nothing else.</summary>
    /// <exception cref="PairingStoreException">
    /// The configuration is corrupt or inaccessible. It is left untouched.
    /// </exception>
    void SaveLocksWhenPhoneLeaves(bool isEnabled);
}

/// <param name="PcId">Identity of this PC.</param>
/// <param name="Phone">Null until the first pairing.</param>
/// <param name="LocksWhenPhoneLeaves">Choice of the user, whether a phone is paired or not.</param>
public sealed record PairingState(PcId PcId, PairedPhone? Phone, bool LocksWhenPhoneLeaves = true);
