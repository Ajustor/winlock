using Windows.Devices.Bluetooth;
using WinLock.Domain;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>What the presence probe needs from Windows. Separate so that it can be tested without a radio.</summary>
internal interface IPhoneQuery
{
    /// <summary>False if Bluetooth is missing or off, or if its state is unknown.</summary>
    Task<bool> IsRadioOnAsync(CancellationToken cancellationToken);

    /// <summary>Asks the phone for its services, over the air. Null if it is not paired in Windows.</summary>
    /// <param name="address">Never log it.</param>
    /// <param name="cancellationToken">Windows may ignore it.</param>
    Task<PhoneReply?> QueryAsync(BluetoothAddress address, CancellationToken cancellationToken);
}

/// <param name="Error">Result given by Windows.</param>
/// <param name="Services">Number of services, if there is no error.</param>
/// <param name="IsConnected">Whether Windows sees a link with the phone just after the question.</param>
internal readonly record struct PhoneReply(BluetoothError Error, int Services, bool IsConnected);
