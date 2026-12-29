using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.TestSupport;

namespace WinLock.Application.Tests.Fakes;

internal sealed class FakePairingStore : IPairingStore
{
    public PairedPhone? Phone { get; set; }

    public bool LoadFails { get; set; }

    public bool SaveFails { get; set; }

    public PairingState Load() =>
        LoadFails ? throw new PairingStoreException("corrupt") : new PairingState(TestVectors.PcId, Phone);

    public void SavePhone(PairedPhone phone) =>
        Phone = SaveFails ? throw new PairingStoreException("disk full") : phone;
}
