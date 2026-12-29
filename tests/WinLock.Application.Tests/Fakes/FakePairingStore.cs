using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.TestSupport;

namespace WinLock.Application.Tests.Fakes;

internal sealed class FakePairingStore : IPairingStore
{
    public PairedPhone? Phone { get; set; }

    public bool LocksWhenPhoneLeaves { get; set; } = true;

    public bool LoadFails { get; set; }

    public bool SaveFails { get; set; }

    public PairingState Load() =>
        LoadFails ? throw new PairingStoreException("corrupt") : new PairingState(TestVectors.PcId, Phone, LocksWhenPhoneLeaves);

    public void SavePhone(PairedPhone phone) =>
        Phone = SaveFails ? throw new PairingStoreException("disk full") : phone;

    public void SaveAddress(ReadOnlyMemory<byte> keyId, BluetoothAddress address)
    {
        if (SaveFails)
        {
            throw new PairingStoreException("disk full");
        }

        if (Phone is { Address: null } phone && phone.Owns(keyId.Span))
        {
            Phone = phone.WithAddress(address);
        }
    }

    public void SaveLocksWhenPhoneLeaves(bool isEnabled) =>
        LocksWhenPhoneLeaves = SaveFails ? throw new PairingStoreException("disk full") : isEnabled;
}
