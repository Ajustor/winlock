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
}

public sealed record PairingState(PcId PcId, PairedPhone? Phone);
