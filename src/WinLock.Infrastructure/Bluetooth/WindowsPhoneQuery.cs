using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;
using WinLock.Domain;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>Service discovery (SDP) through WinRT. The phone answers it even if its application is stopped.</summary>
internal sealed class WindowsPhoneQuery : IPhoneQuery
{
    public async Task<bool> IsRadioOnAsync(CancellationToken cancellationToken)
    {
        var radio = await WindowsBluetooth.FindRadioAsync(cancellationToken).ConfigureAwait(false);
        return radio?.State == RadioState.On;
    }

    public async Task<PhoneReply?> QueryAsync(BluetoothAddress address, CancellationToken cancellationToken)
    {
        using var device = await BluetoothDevice.FromBluetoothAddressAsync(address.Value)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        if (device is not { DeviceInformation.Pairing.IsPaired: true })
        {
            return null;
        }

        // Uncached: "retrieve values from the Bluetooth device". The cache would answer for an absent phone.
        var result = await device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        var isConnected = device.ConnectionStatus == BluetoothConnectionStatus.Connected;
        if (result.Error != BluetoothError.Success)
        {
            return new PhoneReply(result.Error, 0, isConnected);
        }

        var services = result.Services;
        foreach (var service in services)
        {
            service.Dispose();
        }

        return new PhoneReply(BluetoothError.Success, services.Count, isConnected);
    }
}
