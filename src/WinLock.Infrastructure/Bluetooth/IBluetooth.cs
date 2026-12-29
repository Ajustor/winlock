using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Bluetooth;

internal enum BluetoothAvailability
{
    NoAdapter,
    Off,
    On,
}

/// <summary>What the transport needs from Windows. Separate so that the restarts can be tested without a radio.</summary>
internal interface IBluetooth : IDisposable
{
    /// <summary>
    /// The adapter or its radio changed: a listener may be dead. Raised from any thread, sometimes for
    /// nothing. Windows does not promise it: ask <see cref="GetAvailabilityAsync"/> from time to time.
    /// </summary>
    event Action? Changed;

    Task<BluetoothAvailability> GetAvailabilityAsync(CancellationToken cancellationToken);

    /// <summary>Accepts connections until the result is disposed, which leaves the accepted ones open.</summary>
    /// <param name="accepted">Called from any thread, with a connection to serve, whose stream is to be disposed. It does not block.</param>
    /// <param name="cancellationToken">Gives up starting.</param>
    Task<IDisposable> ListenAsync(Action<PhoneLink> accepted, CancellationToken cancellationToken);
}
