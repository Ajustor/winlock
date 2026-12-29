using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Networking.Sockets;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>
/// Bluetooth through WinRT. Reading the state of the radio needs a process of the same architecture as
/// Windows. No manifest declaration is needed outside a package.
/// </summary>
internal sealed class WindowsBluetooth(IEventLog log) : IBluetooth
{
    private static readonly Guid ServiceUuid = new("7c1f0b5e-3a64-4d0e-9b57-52a1c8e6d94f");

    /// <summary>Longest search for the device behind a connection.</summary>
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(3);

    private DeviceWatcher? _adapters;
    private volatile bool _isEnumerated;
    private Radio? _radio;

    public event Action? Changed;

    /// <summary>Null if there is no Bluetooth, or not the kind that the phone uses.</summary>
    public static async Task<Radio?> FindRadioAsync(CancellationToken cancellationToken)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return adapter is { IsClassicSupported: true }
            ? await adapter.GetRadioAsync().AsTask(cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <remarks>Called one at a time.</remarks>
    public async Task<BluetoothAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
    {
        WatchAdapters();
        var radio = await FindRadioAsync(cancellationToken).ConfigureAwait(false);
        if (radio is null)
        {
            return BluetoothAvailability.NoAdapter;
        }

        Watch(radio);
        return radio.State is RadioState.Off or RadioState.Disabled ? BluetoothAvailability.Off : BluetoothAvailability.On;
    }

    public async Task<IDisposable> ListenAsync(Action<PhoneLink> accepted, CancellationToken cancellationToken)
    {
        var provider = await RfcommServiceProvider.CreateAsync(RfcommServiceId.FromUuid(ServiceUuid))
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        var listener = new StreamSocketListener();
        try
        {
            listener.ConnectionReceived += (sender, e) => _ = AcceptAsync(e.Socket, accepted);

            // Windows refuses the links it cannot encrypt, which requires an authenticated device.
            await listener
                .BindServiceNameAsync(
                    provider.ServiceId.AsString(), SocketProtectionLevel.BluetoothEncryptionWithAuthentication)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            // The caller may have given up while Windows was still working: nobody would close this.
            cancellationToken.ThrowIfCancellationRequested();

            // Not discoverable: the devices already paired in Windows do not need it.
            provider.StartAdvertising(listener, radioDiscoverable: false);
            return new Service(provider, listener);
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_adapters is not null)
        {
            _adapters.Added -= OnAdapterAdded;
            _adapters.EnumerationCompleted -= OnAdaptersEnumerated;
            _adapters.Removed -= OnAdapterRemoved;
            if (_adapters.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                _adapters.Stop();
            }
        }

        if (_radio is not null)
        {
            _radio.StateChanged -= OnRadioChanged;
        }
    }

    private void OnAdapterAdded(DeviceWatcher sender, DeviceInformation device)
    {
        // The adapters already present are also reported once, at the start.
        if (_isEnumerated)
        {
            Changed?.Invoke();
        }
    }

    private void OnAdaptersEnumerated(DeviceWatcher sender, object e) => _isEnumerated = true;

    private void OnAdapterRemoved(DeviceWatcher sender, DeviceInformationUpdate device) => Changed?.Invoke();

    private void OnRadioChanged(Radio sender, object e) => Changed?.Invoke();

    /// <summary>Not in the constructor: a failure must not prevent the lock from starting.</summary>
    private void WatchAdapters()
    {
        if (_adapters is null)
        {
            _adapters = DeviceInformation.CreateWatcher(BluetoothAdapter.GetDeviceSelector());
            _adapters.Added += OnAdapterAdded;
            _adapters.EnumerationCompleted += OnAdaptersEnumerated;
            _adapters.Removed += OnAdapterRemoved;
        }

        if (_adapters.Status is DeviceWatcherStatus.Created or DeviceWatcherStatus.Stopped or DeviceWatcherStatus.Aborted)
        {
            _isEnumerated = false;
            _adapters.Start();
        }
    }

    private void Watch(Radio radio)
    {
        if (_radio is not null)
        {
            _radio.StateChanged -= OnRadioChanged;
        }

        _radio = radio;
        _radio.StateChanged += OnRadioChanged;
    }

    /// <summary>Never throws: nobody waits for it.</summary>
    private async Task AcceptAsync(StreamSocket socket, Action<PhoneLink> accepted)
    {
        try
        {
            var (protection, address) = await IdentifyAsync(socket).ConfigureAwait(false);
            if (protection == DevicePairingProtectionLevel.EncryptionAndAuthentication)
            {
                accepted(new PhoneLink(new SocketStream(socket), new BluetoothAddress(address)));
                return;
            }

            log.Write($"Bluetooth: connection refused, pairing in Windows: {protection?.ToString() ?? "none"}.");
        }
        catch (Exception exception)
        {
            log.Write($"Bluetooth: connection dropped: {exception.GetType().Name} (0x{exception.HResult:X8}).");
        }

        socket.Dispose();
    }

    /// <summary>
    /// Second check, on the pairing itself: a device paired without comparing a code, as headsets are,
    /// is encrypted but not authenticated. No protection level if the device is not paired.
    /// </summary>
    private static async Task<(DevicePairingProtectionLevel? Protection, ulong Address)> IdentifyAsync(StreamSocket socket)
    {
        using var timeout = new CancellationTokenSource(LookupTimeout);
        using var device = await BluetoothDevice.FromHostNameAsync(socket.Information.RemoteHostName)
            .AsTask(timeout.Token)
            .WaitAsync(timeout.Token)
            .ConfigureAwait(false);
        return device?.DeviceInformation.Pairing is { IsPaired: true } pairing
            ? (pairing.ProtectionLevel, device.BluetoothAddress)
            : (null, 0);
    }

    private sealed class Service(RfcommServiceProvider provider, StreamSocketListener listener) : IDisposable
    {
        public void Dispose()
        {
            Attempt(provider.StopAdvertising);
            Attempt(listener.Dispose);
        }

        private static void Attempt(Action step)
        {
            try
            {
                step();
            }
            catch (Exception)
            {
                // The adapter is gone, and the service with it.
            }
        }
    }
}
