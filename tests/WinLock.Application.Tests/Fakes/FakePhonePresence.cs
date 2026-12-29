using System.Collections.Concurrent;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Application.Tests.Fakes;

/// <summary>Answers as the test decides, at once or later.</summary>
internal sealed class FakePhonePresence : IPhonePresence
{
    private readonly ConcurrentQueue<BluetoothAddress> _probes = [];
    private volatile int _running;

    public PhoneProbe Result { get; set; } = PhoneProbe.Answered;

    public Exception? Failure { get; set; }

    /// <summary>When set, a probe lasts until this completes, whatever its cancellation.</summary>
    public TaskCompletionSource<PhoneProbe>? Pending { get; set; }

    public IReadOnlyList<BluetoothAddress> Probes => [.. _probes];

    /// <summary>Set if two probes have overlapped.</summary>
    public bool HasOverlapped { get; private set; }

    public async Task<PhoneProbe> ProbeAsync(BluetoothAddress address, CancellationToken cancellationToken)
    {
        HasOverlapped |= Interlocked.Increment(ref _running) > 1;
        _probes.Enqueue(address);
        try
        {
            return Failure is { } failure ? throw failure : Pending is { } pending ? await pending.Task : Result;
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }
}

internal sealed class FakePhoneTransport : IPhoneTransport
{
    public PhoneTransportState State { get; set; } = PhoneTransportState.Listening;

    public void Start(Func<PhoneLink, Task> serve) => throw new NotSupportedException();
}
