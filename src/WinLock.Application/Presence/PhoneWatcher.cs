using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Application.Presence;

/// <summary>
/// Locks when the phone leaves while the session is open. It locks only a session during which the phone
/// has already answered: opening Windows with the PIN, without the phone, must not lock again.
/// </summary>
public sealed class PhoneWatcher : IDisposable
{
    /// <summary>From the start of a probe to the start of the next one.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(10);

    /// <summary>Unanswered probes in a row before locking.</summary>
    public const int MaxMisses = 3;

    /// <summary>Shortest time without an answer before locking.</summary>
    public static readonly TimeSpan MinSilence = TimeSpan.FromSeconds(20);

    /// <summary>Longest wait for a probe, which should have ended by itself.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Pause after a late probe, or while a phone is connected.</summary>
    internal static readonly TimeSpan ShortPause = TimeSpan.FromSeconds(1);

    /// <summary>A step that ends this late means that the PC has slept.</summary>
    internal static readonly TimeSpan SleepThreshold = TimeSpan.FromSeconds(5);

    private readonly LockController _controller;
    private readonly IPairingStore _store;
    private readonly IPhonePresence _presence;
    private readonly IPhoneTransport _transport;
    private readonly TimeProvider _time;
    private readonly IEventLog _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopping;

    // Everything below, up to the blank line, is protected by this lock. Nothing slow happens inside.
    private readonly Lock _lock = new();
    private int _connections;
    private int _version;
    private int _opening;
    private bool _isArmed;
    private int _misses;
    private long _lastAnswer;

    private Task<PhoneProbe> _probe = Task.FromResult(PhoneProbe.Inconclusive);
    private Task? _running;
    private string? _lastFailure;
    private bool _isDisposed;

    /// <param name="controller">State of the lock, and the only way to lock.</param>
    /// <param name="store">Paired phone and setting, read again before each probe.</param>
    /// <param name="presence">Asks the phone.</param>
    /// <param name="transport">Tells whether the Bluetooth of the PC works.</param>
    /// <param name="time">Clock.</param>
    /// <param name="log">Diagnostic log.</param>
    public PhoneWatcher(
        LockController controller,
        IPairingStore store,
        IPhonePresence presence,
        IPhoneTransport transport,
        TimeProvider time,
        IEventLog log)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(presence);
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _controller = controller;
        _store = store;
        _presence = presence;
        _transport = transport;
        _time = time;
        _log = log;
        _stopping = _stop.Token;
    }

    /// <summary>Returns at once; to call only once.</summary>
    public void Start()
    {
        if (_running is not null)
        {
            throw new InvalidOperationException("Already started.");
        }

        // Away from the calling thread, which may be the one of the interface.
        _running = Task.Run(RunAsync);
    }

    /// <summary>
    /// Saves the choice of the user. It takes effect at once: a lock already decided, but not started, is
    /// abandoned.
    /// </summary>
    /// <exception cref="PairingStoreException">The choice could not be saved: nothing changes.</exception>
    public void SetEnabled(bool isEnabled)
    {
        _store.SaveLocksWhenPhoneLeaves(isEnabled);
        lock (_lock)
        {
            _version++;
            Disarm();
        }

        _log.Write($"Lock when the phone leaves: {(isEnabled ? "on" : "off")}.");
    }

    /// <summary>
    /// A connection starts: until <see cref="OnDisconnected"/>, no probe disturbs it and no lock is decided.
    /// </summary>
    public void OnConnected()
    {
        lock (_lock)
        {
            _connections++;
        }
    }

    public void OnDisconnected()
    {
        lock (_lock)
        {
            _connections--;
        }
    }

    /// <summary>
    /// The paired phone has just proved its key, or a new phone was paired: worth an answer. To call once
    /// the request has had its effect, so that the answer belongs to the session it opened.
    /// </summary>
    public void OnAuthenticated()
    {
        var opening = _controller.Openings;
        lock (_lock)
        {
            // A probe in progress may be about the previous phone, and is older than this proof anyway.
            _version++;
            _opening = opening;
            Arm();
        }
    }

    /// <summary>Stops watching. A probe already sent ends by itself.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        lock (_lock)
        {
            _version++;
            Disarm();
        }

        _stop.Cancel();

        // Bounded: the process is about to end anyway.
        if (_running is null || _running.Wait(TimeSpan.FromSeconds(5)))
        {
            _stop.Dispose();
        }
    }

    private async Task RunAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            var start = _time.GetTimestamp();
            TimeSpan period;
            try
            {
                period = await StepAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // This loop must go on: without it, nothing would lock when the phone leaves.
                Forget(Describe(exception));
                period = Period;
            }

            var pause = period - _time.GetElapsedTime(start);
            pause = pause > ShortPause ? pause : ShortPause;
            start = _time.GetTimestamp();
            await Task.Delay(pause, _time, _stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (_time.GetElapsedTime(start) > pause + SleepThreshold)
            {
                Forget("the PC has slept");
            }
        }
    }

    /// <summary>Returns the time from the start of this step to the start of the next one.</summary>
    private async Task<TimeSpan> StepAsync()
    {
        // Before reading anything: a change made from now on cancels the conclusion.
        if (!TryBegin(out var attempt))
        {
            return ShortPause;
        }

        if (_controller.State != LockState.Unlocked)
        {
            return Period;
        }

        var state = _store.Load();
        if (!state.LocksWhenPhoneLeaves || state.Phone?.Address is not { } address)
        {
            Conclude(attempt, PhoneProbe.Inconclusive, "nothing to watch");
            return Period;
        }

        var (probe, reason) = await ProbeAsync(address).ConfigureAwait(false);
        if (Conclude(attempt, probe, reason) is { } lost)
        {
            await _controller.LockAsync(lost, () => IsCurrent(attempt)).ConfigureAwait(false);
        }

        return Period;
    }

    /// <summary>Never two at once, even if a probe outlives its limit.</summary>
    private async Task<(PhoneProbe Probe, string Reason)> ProbeAsync(BluetoothAddress address)
    {
        if (_transport.State != PhoneTransportState.Listening)
        {
            return (PhoneProbe.Inconclusive, $"Bluetooth of the PC: {_transport.State}");
        }

        if (!_probe.IsCompleted)
        {
            return (PhoneProbe.Inconclusive, "the previous probe has not ended");
        }

        var start = _time.GetTimestamp();
        using var deadline = new CancellationTokenSource(ProbeTimeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, _stopping);
        PhoneProbe probe;
        try
        {
            _probe = _presence.ProbeAsync(address, stop.Token);
            probe = await _probe.WaitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!_stopping.IsCancellationRequested)
        {
            return (PhoneProbe.Inconclusive, "the probe did not end in time");
        }

        if (_time.GetElapsedTime(start) > ProbeTimeout + SleepThreshold)
        {
            return (PhoneProbe.Inconclusive, "the PC has slept");
        }

        // An adapter that fails during the probe must not pass for a phone that has left.
        return probe == PhoneProbe.Missed && _transport.State != PhoneTransportState.Listening
            ? (PhoneProbe.Inconclusive, $"Bluetooth of the PC: {_transport.State}")
            : (probe, "the PC could not ask the phone");
    }

    /// <summary>Returns false while a phone is connected.</summary>
    private bool TryBegin(out Attempt attempt)
    {
        var opening = _controller.Openings;
        lock (_lock)
        {
            if (_opening != opening)
            {
                // The phone must answer again after each opening of the session.
                _opening = opening;
                Disarm();
            }

            attempt = new Attempt(_version, opening);
            return _connections == 0;
        }
    }

    /// <summary>Returns why the PC must be locked, or null.</summary>
    private string? Conclude(Attempt attempt, PhoneProbe probe, string reason)
    {
        bool wasArmed;
        lock (_lock)
        {
            if (!IsCurrentCore(attempt))
            {
                return null;
            }

            wasArmed = _isArmed;
            if (probe == PhoneProbe.Missed)
            {
                var silence = _time.GetElapsedTime(_lastAnswer);
                return wasArmed && ++_misses >= MaxMisses && silence >= MinSilence
                    ? $"the phone is gone, {_misses} probes without an answer, last answer {(int)silence.TotalSeconds} s ago"
                    : null;
            }

            if (probe == PhoneProbe.Answered)
            {
                Arm();
            }
            else
            {
                Disarm();
            }
        }

        if (wasArmed != (probe == PhoneProbe.Answered))
        {
            _log.Write(wasArmed
                ? $"Phone watch suspended until the phone answers: {reason}."
                : "Phone watch: the phone answers, the PC will lock if it leaves.");
        }

        return null;
    }

    /// <summary>Asked again when the lock starts: the phone may have come back, or the user changed their mind.</summary>
    private bool IsCurrent(Attempt attempt)
    {
        lock (_lock)
        {
            return IsCurrentCore(attempt);
        }
    }

    private bool IsCurrentCore(Attempt attempt) =>
        attempt.Version == _version && attempt.Opening == _controller.Openings && _connections == 0;

    /// <summary>Nothing can be concluded, whatever was in progress.</summary>
    private void Forget(string reason)
    {
        bool wasArmed;
        lock (_lock)
        {
            wasArmed = _isArmed;
            Disarm();
        }

        // Written once while it repeats.
        if (wasArmed || reason != _lastFailure)
        {
            _lastFailure = reason;
            _log.Write($"Phone watch suspended until the phone answers: {reason}.");
        }
    }

    private void Arm()
    {
        _isArmed = true;
        _misses = 0;
        _lastAnswer = _time.GetTimestamp();
    }

    private void Disarm()
    {
        _isArmed = false;
        _misses = 0;
    }

    /// <summary>Not the message: it could name the phone.</summary>
    private static string Describe(Exception exception) => $"{exception.GetType().Name} (0x{exception.HResult:X8})";

    /// <summary>What a probe was about. Its result is worth nothing once one of them has changed.</summary>
    /// <param name="Version">Changes with the setting, the phone, and each signature.</param>
    /// <param name="Opening">Changes each time the session opens.</param>
    private readonly record struct Attempt(int Version, int Opening);
}
