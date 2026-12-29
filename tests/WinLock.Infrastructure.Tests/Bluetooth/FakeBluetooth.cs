using System.Collections.Concurrent;
using WinLock.Application.Ports;
using WinLock.Infrastructure.Bluetooth;

namespace WinLock.Infrastructure.Tests.Bluetooth;

internal sealed class FakeBluetooth : IBluetooth
{
    private readonly ConcurrentQueue<Listener> _listeners = [];
    private int _queries;

    public event Action? Changed;

    public BluetoothAvailability Availability { get; set; } = BluetoothAvailability.On;

    /// <summary>Thrown by both calls.</summary>
    public Exception? Failure { get; set; }

    /// <summary>When true, both calls never complete and ignore the cancellation.</summary>
    public bool IsStuck { get; set; }

    public bool IsDisposed { get; private set; }

    public int Queries => _queries;

    public IReadOnlyList<Listener> Listeners => [.. _listeners];

    public int Active => _listeners.Count(listener => !listener.IsDisposed);

    public void RaiseChanged() => Changed?.Invoke();

    public async Task<BluetoothAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _queries);
        await MisbehaveAsync();
        return Availability;
    }

    public async Task<IDisposable> ListenAsync(Action<PhoneLink> accepted, CancellationToken cancellationToken)
    {
        await MisbehaveAsync();
        var listener = new Listener(accepted);
        _listeners.Enqueue(listener);
        return listener;
    }

    public void Dispose() => IsDisposed = true;

    private Task MisbehaveAsync() => IsStuck
        ? new TaskCompletionSource().Task
        : Failure is { } failure ? Task.FromException(failure) : Task.CompletedTask;

    internal sealed class Listener(Action<PhoneLink> accepted) : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Accept(PhoneLink link) => accepted(link);

        public void Dispose() => IsDisposed = true;
    }
}
