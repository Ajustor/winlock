using System.Collections.Concurrent;
using WinLock.Application.Ports;
using WinLock.Infrastructure.Bluetooth;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Bluetooth;

/// <summary>Restarts of the listener, with a simulated adapter: nothing is ever advertised.</summary>
public sealed class RfcommTransportTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeBluetooth _bluetooth = new();
    private readonly MemoryLog _log = new();
    private readonly ConcurrentQueue<PhoneLink> _served = [];
    private readonly RfcommTransport _transport;

    public RfcommTransportTests() => _transport = new RfcommTransport(_bluetooth, _time, _log);

    public void Dispose() => _transport.Dispose();

    [Fact]
    public async Task ListensAndHandsOverTheConnections()
    {
        await StartAsync();
        using var stream = new MemoryStream();

        var link = new PhoneLink(stream, TestVectors.Address);

        _bluetooth.Listeners[0].Accept(link);

        Assert.Same(link, Assert.Single(_served));
        Assert.Throws<InvalidOperationException>(() => _transport.Start(_ => Task.CompletedTask));
    }

    [Theory]
    [InlineData((int)BluetoothAvailability.Off, PhoneTransportState.BluetoothOff)]
    [InlineData((int)BluetoothAvailability.NoAdapter, PhoneTransportState.NoAdapter)]
    public async Task StartsWithoutBluetoothThenListensAsSoonAsItComesBack(int availability, PhoneTransportState expected)
    {
        _bluetooth.Availability = (BluetoothAvailability)availability;
        Start();
        await WaitUntilAsync(() => _transport.State == expected);
        Assert.Empty(_bluetooth.Listeners);

        _bluetooth.Availability = BluetoothAvailability.On;
        _bluetooth.RaiseChanged();

        await AdvanceUntilAsync(IsListening, RfcommTransport.SettleDelay);
    }

    [Fact]
    public async Task BluetoothComingBackIsNoticedEvenIfItIsNotReported()
    {
        _bluetooth.Availability = BluetoothAvailability.Off;
        Start();
        await AdvanceAsync(TimeSpan.FromMinutes(5));

        _bluetooth.Availability = BluetoothAvailability.On;

        await AdvanceUntilAsync(IsListening, RfcommTransport.MaxRetryDelay);
    }

    [Fact]
    public async Task TurningBluetoothOffThenOnReplacesTheListener()
    {
        await StartAsync();

        _bluetooth.Availability = BluetoothAvailability.Off;
        _bluetooth.RaiseChanged();
        await AdvanceUntilAsync(
            () => _transport.State == PhoneTransportState.BluetoothOff, RfcommTransport.SettleDelay);
        Assert.Equal(0, _bluetooth.Active);

        _bluetooth.Availability = BluetoothAvailability.On;
        _bluetooth.RaiseChanged();
        await AdvanceUntilAsync(IsListening, RfcommTransport.SettleDelay);
        Assert.Equal(1, _bluetooth.Active);
        Assert.Equal(2, _bluetooth.Listeners.Count);
    }

    [Fact]
    public async Task TurningBluetoothOffIsNoticedEvenIfItIsNotReported()
    {
        await StartAsync();

        _bluetooth.Availability = BluetoothAvailability.Off;

        await AdvanceUntilAsync(
            () => _transport.State == PhoneTransportState.BluetoothOff, RfcommTransport.CheckPeriod);
        Assert.Equal(0, _bluetooth.Active);
    }

    [Fact]
    public async Task AReportedChangeReplacesTheListenerEvenIfBluetoothIsStillOn()
    {
        await StartAsync();

        _bluetooth.RaiseChanged();
        _bluetooth.RaiseChanged();
        _bluetooth.RaiseChanged();

        await AdvanceUntilAsync(() => _bluetooth.Listeners.Count == 2, RfcommTransport.SettleDelay);
        await AdvanceAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, _bluetooth.Listeners.Count);
        Assert.Equal(1, _bluetooth.Active);
    }

    [Fact]
    public async Task AHealthyListenerIsKept()
    {
        await StartAsync();

        await AdvanceAsync(TimeSpan.FromMinutes(10));

        Assert.Single(_bluetooth.Listeners);
        Assert.True(IsListening());
    }

    [Fact]
    public async Task ASleepReplacesTheListener()
    {
        await StartAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        // The timers of a sleeping PC all fire late, at once.
        _time.Advance(TimeSpan.FromHours(1));

        await WaitUntilAsync(() => _bluetooth.Listeners.Count == 2 && IsListening());
        Assert.Equal(1, _bluetooth.Active);
    }

    [Fact]
    public async Task FailuresAreRetriedLessAndLessOften()
    {
        _bluetooth.Failure = new InvalidOperationException("name of a device");
        Start();
        await WaitUntilAsync(() => _bluetooth.Queries == 1);

        await AdvanceAsync(TimeSpan.FromSeconds(31));
        Assert.InRange(_bluetooth.Queries, 2, 6);
        var queries = _bluetooth.Queries;
        await AdvanceAsync(TimeSpan.FromMinutes(5));
        Assert.InRange(_bluetooth.Queries - queries, 3, 11);

        var message = Assert.Single(_log.Messages);
        Assert.DoesNotContain("name of a device", message, StringComparison.Ordinal);

        _bluetooth.Failure = null;
        await AdvanceUntilAsync(IsListening, RfcommTransport.MaxRetryDelay);
    }

    [Fact]
    public async Task AFailedCheckReplacesTheListener()
    {
        await StartAsync();

        _bluetooth.Failure = new IOException();
        await AdvanceUntilAsync(() => _bluetooth.Active == 0, RfcommTransport.CheckPeriod);

        _bluetooth.Failure = null;
        await AdvanceUntilAsync(IsListening, RfcommTransport.MaxRetryDelay);
    }

    [Fact]
    public async Task AStuckWindowsCallIsGivenUp()
    {
        _bluetooth.IsStuck = true;
        Start();
        await WaitUntilAsync(() => _bluetooth.Queries == 1);
        _bluetooth.IsStuck = false;

        await AdvanceUntilAsync(IsListening, RfcommTransport.CallTimeout + RfcommTransport.MinRetryDelay);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StoppingReleasesEverything(bool isOn)
    {
        _bluetooth.Availability = isOn ? BluetoothAvailability.On : BluetoothAvailability.Off;
        Start();
        await WaitUntilAsync(() => _transport.State != PhoneTransportState.Unavailable);

        _transport.Dispose();

        Assert.Equal(0, _bluetooth.Active);
        Assert.True(_bluetooth.IsDisposed);
        _bluetooth.RaiseChanged();
    }

    private void Start() => _transport.Start(link =>
    {
        _served.Enqueue(link);
        return Task.CompletedTask;
    });

    private async Task StartAsync()
    {
        Start();
        await WaitUntilAsync(IsListening);
    }

    private bool IsListening() => _transport.State == PhoneTransportState.Listening;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var stop = new CancellationTokenSource(Patience);
        while (!condition())
        {
            await Task.Delay(5, stop.Token);
        }
    }

    /// <summary>By small steps, so that the loop can start its next timer.</summary>
    private Task AdvanceAsync(TimeSpan duration) => AdvanceUntilAsync(() => false, duration, mustSucceed: false);

    private async Task AdvanceUntilAsync(Func<bool> condition, TimeSpan limit, bool mustSucceed = true)
    {
        // Slack: the loop may start its next timer later than what the test has observed.
        limit = mustSucceed ? (2 * limit) + TimeSpan.FromSeconds(1) : limit;
        var step = limit > TimeSpan.FromMinutes(1) ? TimeSpan.FromSeconds(5) : TimeSpan.FromMilliseconds(500);
        for (var elapsed = TimeSpan.Zero; elapsed < limit && !condition(); elapsed += step)
        {
            _time.Advance(step);
            await Task.Delay(2);
        }

        if (mustSucceed)
        {
            await WaitUntilAsync(condition);
        }
    }
}
