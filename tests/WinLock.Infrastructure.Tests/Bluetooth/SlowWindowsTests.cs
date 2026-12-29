using Windows.Devices.Bluetooth;
using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Domain;
using WinLock.Infrastructure.Bluetooth;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Bluetooth;

/// <summary>The watch and the real probe together, when Windows takes long to give up an absent phone.</summary>
public sealed class SlowWindowsTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly MemoryLog _log = new();
    private readonly NoDevice _device = new();
    private readonly LockController _controller;

    public SlowWindowsTests() => _controller = new LockController(
        _device, _device, _device, _device, _device, new PairingWindow(_time), _log);

    public void Dispose() => _controller.Dispose();

    [Theory]
    [InlineData(5)]
    [InlineData(25)]
    [InlineData(1000)]
    public async Task AnAbsentPhoneLocksHoweverLongWindowsTakes(int seconds)
    {
        var query = new SlowQuery(_time, TimeSpan.FromSeconds(seconds));
        using var watcher = new PhoneWatcher(
            _controller, _device, new BluetoothPresence(query, _time, _log), _device, _time, _log);
        watcher.OnAuthenticated();
        watcher.Start();

        var elapsed = TimeSpan.Zero;
        while (_controller.State == LockState.Unlocked && elapsed < TimeSpan.FromSeconds(60))
        {
            // Slowly enough for the watch to follow the clock.
            await Task.Delay(15, TestContext.Current.CancellationToken);
            _time.Advance(TimeSpan.FromMilliseconds(500));
            elapsed += TimeSpan.FromMilliseconds(500);
        }

        Assert.True(_controller.State == LockState.Locked, string.Join('\n', _log.Messages));
        Assert.True(elapsed >= PhoneWatcher.MinSilence, $"Locked after {elapsed}.");
        Assert.False(query.HasOverlapped);
    }

    /// <summary>Ignores the cancellation, as Windows may do.</summary>
    private sealed class SlowQuery(TimeProvider time, TimeSpan duration) : IPhoneQuery
    {
        private int _running;

        public bool HasOverlapped { get; private set; }

        public Task<bool> IsRadioOnAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public async Task<PhoneReply?> QueryAsync(BluetoothAddress address, CancellationToken cancellationToken)
        {
            HasOverlapped |= Interlocked.Increment(ref _running) > 1;
            await Task.Delay(duration, time, CancellationToken.None);
            Interlocked.Decrement(ref _running);
            return new PhoneReply(BluetoothError.DeviceNotConnected, 0, IsConnected: false);
        }
    }

    /// <summary>Every other port, without any effect.</summary>
    private sealed class NoDevice :
        ILockScreen, IInputBlocker, IWindowsSession, IPowerManager, IGuardianLink, IPhoneTransport, IPairingStore
    {
        event Action<string>? ILockScreen.Failed { add { } remove { } }

        event Action<string>? IInputBlocker.Failed { add { } remove { } }

        event Action<string>? IWindowsSession.Failed { add { } remove { } }

        event Action<string>? IGuardianLink.Failed { add { } remove { } }

        public event Action? Locked { add { } remove { } }

        public event Action? Unlocked { add { } remove { } }

        public event Action? SecureDesktopShown { add { } remove { } }

        public PhoneTransportState State => PhoneTransportState.Listening;

        public void Show() { }

        public void Hide() { }

        public void Block() { }

        public void Unblock() { }

        public void StartWatchingDesktop() { }

        public void StopWatchingDesktop() { }

        public void RequestLock() { }

        public void KeepAwake() { }

        public void AllowSleep() { }

        public void Arm() { }

        public void Disarm() { }

        public void Start(Func<PhoneLink, Task> serve) => throw new NotSupportedException();

        /// <summary>New objects each time, as when reading a file.</summary>
        public PairingState Load() => new(TestVectors.PcId, TestVectors.Phone.WithAddress(TestVectors.Address));

        public void SavePhone(PairedPhone phone) => throw new NotSupportedException();

        public void SaveAddress(ReadOnlyMemory<byte> keyId, BluetoothAddress address) => throw new NotSupportedException();

        public void SaveLocksWhenPhoneLeaves(bool isEnabled) => throw new NotSupportedException();
    }
}
