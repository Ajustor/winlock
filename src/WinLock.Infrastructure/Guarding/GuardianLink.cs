using WinLock.Application.Guarding;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Infrastructure.Guarding;

/// <summary>
/// Keeps a guardian running and watches it, from one dedicated thread. While armed, a lost guardian is
/// reported and not replaced: Windows takes over. Otherwise it is replaced, later and later.
/// </summary>
public sealed class GuardianLink : IGuardianLink, IDisposable
{
    /// <summary>First delay before starting a guardian again; doubles each time.</summary>
    internal static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(1);

    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

    /// <summary>A guardian that lived this long was a good one: the delays start again from the first.</summary>
    internal static readonly TimeSpan StableAfter = TimeSpan.FromSeconds(60);

    /// <summary>Longest wait for a new guardian to connect.</summary>
    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Longest wait for a guardian to confirm. The screen is not covered yet meanwhile.</summary>
    internal static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan ArmedCheckPeriod = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IdleCheckPeriod = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(1);

    private readonly IGuardianLauncher _launcher;
    private readonly TimeProvider _time;
    private readonly IEventLog _log;
    private readonly TimeSpan _confirmTimeout;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private readonly SilenceDetector _silence;
    private volatile bool _isStopping;
    private bool _isDisposed;

    // Shared with the callers of Arm and Disarm.
    private readonly Lock _lock = new();
    private GuardMessage _state;
    private TaskCompletionSource? _confirmation;
    private volatile bool _isRunning;

    // Only used by the thread of this object.
    private Pulse _pulse = new([], () => { });
    private volatile bool _isPulseAnswered;
    private IGuardianPeer? _peer;
    private bool _isConnected;
    private long _launchedAt;
    private long _lastPulse;
    private int _sentSequence;
    private long? _retryFrom;
    private TimeSpan _retryDelay = TimeSpan.Zero;
    private bool _isLossReported;
    private bool _isUnavailableReported;
    private bool _isSlowPulseLogged;

    public GuardianLink(IEventLog log)
        : this(new GuardianLauncher(log), TimeProvider.System, log, ConfirmTimeout)
    {
    }

    internal GuardianLink(IGuardianLauncher launcher, TimeProvider time, IEventLog log, TimeSpan confirmTimeout)
    {
        _launcher = launcher;
        _time = time;
        _log = log;
        _confirmTimeout = confirmTimeout;
        _silence = new SilenceDetector(time);
        _thread = new Thread(Run) { Name = "Guardian link", IsBackground = true, Priority = ThreadPriority.AboveNormal };
    }

    public event Action<string>? Failed;

    /// <summary>
    /// Raised once, from any thread, if no guardian could be started. Every lock then goes to Windows,
    /// until a later attempt succeeds.
    /// </summary>
    public event Action? Unavailable;

    /// <summary>Starts the first guardian and the watch, in the background.</summary>
    /// <param name="responders">Threads that must answer for this process to be considered useful.</param>
    public void Start(IReadOnlyList<Responder> responders)
    {
        SetResponders(responders);
        _isRunning = true;
        _thread.Start();
    }

    public void Arm()
    {
        if (!_isRunning)
        {
            // Armed all the same: if a guardian were still there, it must not be told otherwise.
            _ = SetArmed(true);
            throw new InvalidOperationException("The guardian is not running.");
        }

        Confirm(SetArmed(true));
    }

    public void Disarm()
    {
        var confirmation = SetArmed(false);
        if (_isRunning)
        {
            Confirm(confirmation);
        }
    }

    /// <summary>
    /// Leaves the guardian, which then ends by itself. If it is armed, it first makes sure that Windows
    /// is locked.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _isStopping = true;
        _wake.Set();
        if (_thread.IsAlive && !_thread.Join(TimeSpan.FromSeconds(2)))
        {
            return;
        }

        if (_peer is { } peer)
        {
            peer.Leave();
            if (!ReadState().IsArmed && !SpinWait.SpinUntil(() => peer.HasExited, ExitTimeout))
            {
                peer.Terminate();
            }

            peer.Dispose();
        }

        _wake.Dispose();
    }

    internal void SetResponders(IReadOnlyList<Responder> responders) => _pulse = new Pulse(
        responders,
        () =>
        {
            _isPulseAnswered = true;
            Wake();
        });

    /// <summary>One step of the watch. Never throws while a caller waits for a confirmation.</summary>
    internal void Tick()
    {
        var state = ReadState();

        // Once a loss is reported, Windows takes over: no replacement before the session is open again.
        // But a lock asked just after the start must not prevent the first guardian from starting.
        if (_peer is null && !(state.IsArmed && _isLossReported) && IsRetryDue())
        {
            Launch();
        }

        if (_peer is not { } peer)
        {
            return;
        }

        if (peer.HasExited)
        {
            Lose(peer, "The guardian stopped.", state.IsArmed);
        }
        else if (peer.IsClosed)
        {
            Lose(peer, "The channel of the guardian is closed.", state.IsArmed);
        }
        else if (!peer.IsConnected)
        {
            if (_time.GetElapsedTime(_launchedAt) >= ConnectTimeout)
            {
                Lose(peer, "The guardian did not connect.", state.IsArmed);
            }
        }
        else
        {
            Exchange(peer);
        }
    }

    private void Exchange(IGuardianPeer peer)
    {
        if (!_isConnected)
        {
            _isConnected = true;
            _isLossReported = false;
            _silence.OnBeat();
            _log.Write("Guardian connected.");
            Send(peer, ReadState());
        }

        while (peer.TryReceive(out var message))
        {
            _silence.OnBeat();
            _isLossReported = false;
            OnConfirmed(message);
        }

        // Read again: a change made since the start of this step must not wait for the next one.
        var state = ReadState();
        if (_silence.Measure() >= SilenceDetector.Limit)
        {
            Lose(peer, "The guardian no longer answers.", state.IsArmed);
            if (_peer is null)
            {
                return;
            }
        }

        // An order proves by itself that the controller works: it does not wait for the other threads.
        if (state.Sequence != _sentSequence)
        {
            Send(peer, state);
        }

        if (_isPulseAnswered)
        {
            _isPulseAnswered = false;
            _isSlowPulseLogged = false;
            Send(peer, state);
        }

        var sincePulse = _time.GetElapsedTime(_lastPulse);
        if (sincePulse >= SilenceDetector.BeatPeriod && _pulse.Silent is { Count: > 0 } silent)
        {
            if (state.IsArmed && !_isSlowPulseLogged)
            {
                _isSlowPulseLogged = true;
                _log.Write($"No beat sent to the guardian, waiting for: {string.Join(", ", silent)}.");
            }
        }
        else if (sincePulse >= SilenceDetector.BeatPeriod)
        {
            _lastPulse = _time.GetTimestamp();
            _pulse.Ask();
        }
    }

    private void Send(IGuardianPeer peer, GuardMessage state)
    {
        _sentSequence = state.Sequence;
        peer.Send(state);
    }

    private void Launch()
    {
        _retryFrom = null;
        try
        {
            _launchedAt = _time.GetTimestamp();
            _peer = _launcher.Launch(Wake);
            _isConnected = false;
            _isRunning = true;
        }
        catch (Exception exception)
        {
            _log.Write($"The guardian could not start: {exception.Message}");
            PlanRetry();
        }
    }

    /// <summary>The guardian can no longer be relied on.</summary>
    private void Lose(IGuardianPeer peer, string reason, bool isArmed)
    {
        FailConfirmation(reason);
        if (isArmed)
        {
            // Kept, even silent: if it still works, it is right to lock Windows too.
            if (!_isLossReported)
            {
                _isLossReported = true;
                Failed?.Invoke(reason);
            }

            if (!peer.HasExited)
            {
                return;
            }
        }
        else
        {
            _log.Write(reason);
            if (!peer.HasExited)
            {
                peer.Terminate();
            }
        }

        if (_isConnected && _time.GetElapsedTime(_launchedAt) >= StableAfter)
        {
            _retryDelay = TimeSpan.Zero;
            _isUnavailableReported = false;
        }

        _peer = null;
        peer.Dispose();
        PlanRetry();
    }

    private void PlanRetry()
    {
        _isRunning = false;
        _retryDelay = _retryDelay == TimeSpan.Zero ? MinRetryDelay
            : _retryDelay * 2 < MaxRetryDelay ? _retryDelay * 2
            : MaxRetryDelay;
        _retryFrom = _time.GetTimestamp();
        if (!_isConnected && !_isUnavailableReported)
        {
            _isUnavailableReported = true;
            Unavailable?.Invoke();
        }

        _isConnected = false;
    }

    private bool IsRetryDue() => _retryFrom is not { } from || _time.GetElapsedTime(from) >= _retryDelay;

    private GuardMessage ReadState()
    {
        lock (_lock)
        {
            return _state;
        }
    }

    private Task SetArmed(bool isArmed)
    {
        var confirmation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            _state = new GuardMessage(_state.Sequence + 1, isArmed);
            _confirmation = confirmation;
        }

        Wake();
        return confirmation.Task;
    }

    private void Confirm(Task confirmation)
    {
        if (!confirmation.IsCompleted && Task.WaitAny([confirmation], _confirmTimeout) < 0)
        {
            throw new TimeoutException("The guardian did not confirm in time.");
        }

        confirmation.GetAwaiter().GetResult();
    }

    private void OnConfirmed(GuardMessage message)
    {
        lock (_lock)
        {
            if (message == _state)
            {
                _confirmation?.TrySetResult();
            }
        }
    }

    private void FailConfirmation(string reason)
    {
        lock (_lock)
        {
            _confirmation?.TrySetException(new InvalidOperationException(reason));
        }
    }

    private void Wake()
    {
        try
        {
            _wake.Set();
        }
        catch (ObjectDisposedException)
        {
            // The application is quitting.
        }
    }

    private void Run()
    {
        while (!_isStopping)
        {
            try
            {
                Tick();
            }
            catch (Exception exception)
            {
                // This thread must go on. If it cannot, the guardian no longer hears it, and locks Windows.
                Failed?.Invoke($"Watch of the guardian: {exception}");
                Thread.Sleep(ArmedCheckPeriod);
            }

            _wake.WaitOne(ReadState().IsArmed ? ArmedCheckPeriod : IdleCheckPeriod);
        }
    }
}
