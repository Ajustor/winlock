using System.Threading.Channels;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>
/// Keeps an RFCOMM listener alive. Windows does not tell when a listener dies, so it is replaced
/// whenever something may have broken it: adapter or radio change, sleep, failure to start.
/// </summary>
public sealed class RfcommTransport : IPhoneTransport, IDisposable
{
    /// <summary>First delay after a failure; doubles each time.</summary>
    internal static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(1);

    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>Time given to the adapter after a change; also groups the changes.</summary>
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>How often a running listener is checked.</summary>
    internal static readonly TimeSpan CheckPeriod = TimeSpan.FromSeconds(10);

    /// <summary>A check that comes this late means that the PC has slept.</summary>
    internal static readonly TimeSpan SleepThreshold = TimeSpan.FromSeconds(20);

    /// <summary>Longest wait for an answer from Windows.</summary>
    internal static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);

    private readonly IBluetooth _bluetooth;
    private readonly TimeProvider _time;
    private readonly IEventLog _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopping;
    private readonly Channel<bool> _changes = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private Func<PhoneLink, Task>? _serve;
    private Task _running = Task.CompletedTask;
    private volatile PhoneTransportState _state = PhoneTransportState.Unavailable;
    private string? _lastFailure;
    private bool _isDisposed;

    public RfcommTransport(IEventLog log)
        : this(new WindowsBluetooth(log), TimeProvider.System, log)
    {
    }

    /// <param name="bluetooth">Disposed with this object.</param>
    /// <param name="time">Clock.</param>
    /// <param name="log">Diagnostic log.</param>
    internal RfcommTransport(IBluetooth bluetooth, TimeProvider time, IEventLog log)
    {
        _bluetooth = bluetooth;
        _time = time;
        _log = log;
        _stopping = _stop.Token;
        bluetooth.Changed += OnChanged;
    }

    public PhoneTransportState State => _state;

    public void Start(Func<PhoneLink, Task> serve)
    {
        ArgumentNullException.ThrowIfNull(serve);
        if (Interlocked.CompareExchange(ref _serve, serve, null) is not null)
        {
            throw new InvalidOperationException("Already started.");
        }

        // Away from the calling thread, which may be the one of the interface.
        _running = Task.Run(RunAsync);
    }

    /// <summary>Stops accepting. The open connections end by themselves.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _bluetooth.Changed -= OnChanged;
        _stop.Cancel();

        // Bounded: Windows may be stuck, and the process is about to end anyway.
        if (_running.Wait(TimeSpan.FromSeconds(5)))
        {
            _bluetooth.Dispose();
            _stop.Dispose();
        }
    }

    private void OnChanged() => _changes.Writer.TryWrite(true);

    private async Task RunAsync()
    {
        var retryDelay = MinRetryDelay;
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                var listener = await TryListenAsync().ConfigureAwait(false);
                bool hasChanged;
                if (listener is null)
                {
                    hasChanged = await WaitForChangeAsync(retryDelay).ConfigureAwait(false);
                    retryDelay = hasChanged ? MinRetryDelay : Longer(retryDelay);
                }
                else
                {
                    retryDelay = MinRetryDelay;
                    using (listener)
                    {
                        hasChanged = await WaitUntilDoubtfulAsync().ConfigureAwait(false);
                    }

                    SetState(PhoneTransportState.Unavailable);
                }

                if (hasChanged)
                {
                    await Task.Delay(SettleDelay, _time, _stopping).ConfigureAwait(false);
                    _changes.Reader.TryRead(out _);
                }
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // This loop must go on: without it, no phone could ever connect again.
                LogFailure("unexpected error", exception);
                SetState(PhoneTransportState.Unavailable);
                await Task.Delay(MaxRetryDelay, _time, CancellationToken.None).WaitAsync(_stopping)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Returns null, after setting the state, if Bluetooth is missing, off, or refuses.</summary>
    private async Task<IDisposable?> TryListenAsync()
    {
        try
        {
            var availability = await CallAsync(_bluetooth.GetAvailabilityAsync).ConfigureAwait(false);
            if (availability != BluetoothAvailability.On)
            {
                SetState(ToState(availability));
                return null;
            }

            var listener = await CallAsync(token => _bluetooth.ListenAsync(Accept, token)).ConfigureAwait(false);
            _lastFailure = null;
            SetState(PhoneTransportState.Listening);
            return listener;
        }
        catch (Exception exception) when (!_stopping.IsCancellationRequested)
        {
            LogFailure("the service could not start", exception);
            SetState(PhoneTransportState.Unavailable);
            return null;
        }
    }

    /// <summary>Returns once the listener should be replaced; true after a reported change.</summary>
    private async Task<bool> WaitUntilDoubtfulAsync()
    {
        while (true)
        {
            var start = _time.GetTimestamp();
            if (await WaitForChangeAsync(CheckPeriod).ConfigureAwait(false))
            {
                return true;
            }

            if (_time.GetElapsedTime(start) >= SleepThreshold)
            {
                _log.Write("Bluetooth: restarting the service after a sleep.");
                return false;
            }

            // In case the change was not reported.
            if (!await IsOnAsync().ConfigureAwait(false))
            {
                return false;
            }
        }
    }

    private async Task<bool> IsOnAsync()
    {
        try
        {
            return await CallAsync(_bluetooth.GetAvailabilityAsync).ConfigureAwait(false) == BluetoothAvailability.On;
        }
        catch (Exception exception) when (!_stopping.IsCancellationRequested)
        {
            LogFailure("the adapter does not answer", exception);
            return false;
        }
    }

    /// <summary>Returns false after the timeout.</summary>
    private async Task<bool> WaitForChangeAsync(TimeSpan timeout)
    {
        using var deadline = new CancellationTokenSource(timeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, _stopping);
        try
        {
            return await _changes.Reader.ReadAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!_stopping.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Does not rely on Windows honouring the cancellation.</summary>
    private async Task<T> CallAsync<T>(Func<CancellationToken, Task<T>> call)
    {
        using var deadline = new CancellationTokenSource(CallTimeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, _stopping);
        return await call(stop.Token).WaitAsync(stop.Token).ConfigureAwait(false);
    }

    private void Accept(PhoneLink link) => _ = _serve!(link);

    private void SetState(PhoneTransportState state)
    {
        if (_state != state)
        {
            _state = state;
            _log.Write($"Bluetooth: {state}.");
        }
    }

    /// <summary>Written once while it repeats. Not the message of the exception: it could name a device.</summary>
    private void LogFailure(string what, Exception exception)
    {
        var failure = $"Bluetooth: {what}: {exception.GetType().Name} (0x{exception.HResult:X8}).";
        if (failure != _lastFailure)
        {
            _lastFailure = failure;
            _log.Write(failure);
        }
    }

    private static TimeSpan Longer(TimeSpan retryDelay) =>
        retryDelay * 2 < MaxRetryDelay ? retryDelay * 2 : MaxRetryDelay;

    private static PhoneTransportState ToState(BluetoothAvailability availability) => availability switch
    {
        BluetoothAvailability.NoAdapter => PhoneTransportState.NoAdapter,
        BluetoothAvailability.Off => PhoneTransportState.BluetoothOff,
        _ => PhoneTransportState.Unavailable,
    };
}
