using System.Collections.Concurrent;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Application.Locking;

/// <summary>
/// Use cases of the lock. Every request and event goes through one queue, handled in order by one
/// thread, so that two events never interleave. No method blocks: the UI thread can call them while
/// the queue waits for that same UI thread.
/// </summary>
public sealed class LockController : IDisposable
{
    private readonly ILockScreen _screen;
    private readonly IInputBlocker _input;
    private readonly IWindowsSession _session;
    private readonly IPowerManager _power;
    private readonly IGuardianLink _guardian;
    private readonly PairingWindow _pairing;
    private readonly IEventLog _log;
    private readonly Action? _beforeLock;
    private readonly BlockingCollection<Action> _queue = [];

    // Used by the thread of the queue only.
    private readonly List<TaskCompletionSource<bool>> _awaitingWindows = [];
    private readonly Thread _thread;

    private volatile LockStatus _status = LockStatus.Unlocked;
    private volatile int _openings;
    private bool _isCovered;
    private bool _isStopped;
    private bool _isDisposed;

    /// <param name="screen">Black screen.</param>
    /// <param name="input">Physical input blocking.</param>
    /// <param name="session">Windows session. Start it after building this object, which subscribes to it.</param>
    /// <param name="power">Sleep prevention.</param>
    /// <param name="guardian">Locks Windows if this process stops while the session is covered.</param>
    /// <param name="pairing">Closed by every lock. Only this object may open it.</param>
    /// <param name="log">Diagnostic log.</param>
    /// <param name="beforeLock">Runs before anything is blocked or shown. If it throws, neither happens.</param>
    public LockController(
        ILockScreen screen,
        IInputBlocker input,
        IWindowsSession session,
        IPowerManager power,
        IGuardianLink guardian,
        PairingWindow pairing,
        IEventLog log,
        Action? beforeLock = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(power);
        ArgumentNullException.ThrowIfNull(guardian);
        ArgumentNullException.ThrowIfNull(pairing);
        ArgumentNullException.ThrowIfNull(log);
        _screen = screen;
        _input = input;
        _session = session;
        _power = power;
        _guardian = guardian;
        _pairing = pairing;
        _log = log;
        _beforeLock = beforeLock;

        screen.Failed += ReportAnomaly;
        input.Failed += ReportAnomaly;
        session.Failed += ReportAnomaly;
        guardian.Failed += ReportAnomaly;
        session.SecureDesktopShown += OnSecureDesktopShown;
        session.Locked += OnWindowsLocked;
        session.Unlocked += OnWindowsUnlocked;

        _thread = new Thread(Run) { Name = "Lock", IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// The session was legitimately unlocked, but the black screen or the input blocking could not be
    /// removed. The owner must end the process, which removes both.
    /// </summary>
    public event Action? ReleaseFailed;

    /// <summary>Changes before the matching effects start: anything but Unlocked may be covered.</summary>
    public LockState State => _status.State;

    /// <summary>
    /// Changes each time the session opens, before <see cref="State"/> does: read it first to tell one
    /// opening from the next, even if a whole lock took place in between.
    /// </summary>
    public int Openings => _openings;

    /// <summary>
    /// Locks. Returns false if the PC was not unlocked, or if something failed: the real Windows lock
    /// was then requested.
    /// </summary>
    public Task<bool> LockAsync() => Enqueue(() =>
        !_isStopped && Apply(LockEvent.LockRequested) && _status == LockStatus.Locked);

    /// <summary>Same as <see cref="LockAsync()"/>, for a lock that nobody asked for.</summary>
    /// <param name="reason">Written to the log.</param>
    /// <param name="isStillWanted">
    /// Asked when the lock is about to start, only if the PC is unlocked: other requests may have been
    /// handled since the decision. It must not block.
    /// </param>
    public Task<bool> LockAsync(string reason, Func<bool> isStillWanted)
    {
        ArgumentNullException.ThrowIfNull(isStillWanted);
        return Enqueue(() =>
        {
            if (_isStopped || _status != LockStatus.Unlocked || !isStillWanted())
            {
                return false;
            }

            _log.Write($"Automatic lock: {reason}.");
            return Apply(LockEvent.LockRequested) && _status == LockStatus.Locked;
        });
    }

    /// <summary>
    /// Returns whether the session is protected, by the black screen or by Windows. If Windows has been
    /// asked and has not confirmed, waits for it, possibly forever: the caller sets the limit.
    /// </summary>
    public async Task<bool> WaitUntilProtectedAsync()
    {
        var isProtected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var isAsked = await Enqueue(() =>
        {
            if (_status == LockStatus.WindowsLockPending)
            {
                _awaitingWindows.Add(isProtected);
            }
            else
            {
                isProtected.SetResult(_status != LockStatus.Unlocked);
            }

            return true;
        }).ConfigureAwait(false);
        return isAsked && await isProtected.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// To call once <see cref="Unlocking.UnlockUseCase"/> has returned
    /// <see cref="Unlocking.UnlockOutcome.Accepted"/>, and never otherwise. Returns true only if the
    /// PC was <see cref="LockState.Locked"/>: a phone cannot open Windows.
    /// </summary>
    public Task<bool> UnlockByPhoneAsync() => Enqueue(() => Apply(LockEvent.PhoneAccepted));

    /// <summary>
    /// Switches to the real Windows lock if the PC is <see cref="LockState.Locked"/>; does nothing otherwise.
    /// </summary>
    /// <param name="reason">Written to the log.</param>
    public void ReportAnomaly(string reason) => _ = Enqueue(() => OnAnomaly(reason));

    /// <summary>Opens the pairing window, only if the PC is unlocked.</summary>
    public Task<bool> OpenPairingAsync() => Enqueue(() =>
    {
        if (_isStopped || _status != LockStatus.Unlocked)
        {
            return false;
        }

        _pairing.Open();
        return true;
    });

    /// <summary>
    /// Asks for the permission to quit. If true, every later request is refused; false unless the PC
    /// is unlocked, since quitting would uncover the session.
    /// </summary>
    public Task<bool> StopAsync() => Enqueue(() =>
    {
        if (_status != LockStatus.Unlocked)
        {
            return false;
        }

        _isStopped = true;
        _pairing.Close();
        return true;
    });

    /// <summary>
    /// Runs the action once everything queued so far has been handled, to prove that the queue moves. It
    /// must not block. Never runs once this object is disposed.
    /// </summary>
    public void Ping(Action answered)
    {
        ArgumentNullException.ThrowIfNull(answered);
        _ = Enqueue(() =>
        {
            answered();
            return true;
        });
    }

    /// <summary>Only after <see cref="StopAsync"/> has returned true.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _queue.CompleteAdding();
        if (_thread.Join(TimeSpan.FromSeconds(5)))
        {
            _queue.Dispose();
        }
    }

    /// <summary>Completes once everything queued so far has been handled.</summary>
    internal Task DrainAsync() => Enqueue(() => true);

    private void OnSecureDesktopShown() => ReportAnomaly("Secure desktop shown (Ctrl+Alt+Del or UAC).");

    private void OnWindowsLocked() => _ = Enqueue(() => Apply(LockEvent.WindowsLockConfirmed));

    private void OnWindowsUnlocked() => _ = Enqueue(() => Apply(LockEvent.WindowsUnlocked));

    private Task<bool> Enqueue(Func<bool> action)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _queue.Add(() => completion.SetResult(Guard(action)));
        }
        catch (InvalidOperationException)
        {
            // Disposed, or being disposed: the application is quitting.
            completion.SetResult(false);
        }

        return completion.Task;
    }

    private void Run()
    {
        foreach (var action in _queue.GetConsumingEnumerable())
        {
            action();
        }
    }

    /// <summary>This thread must survive everything: it is the one that asks for the Windows lock.</summary>
    private bool Guard(Func<bool> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception)
        {
            OnAnomaly($"Unexpected error: {exception}");
            return false;
        }
    }

    private bool OnAnomaly(string reason)
    {
        // Act first: writing to the disk can be slow.
        var requested = Apply(LockEvent.AnomalyDetected);
        _log.Write($"Anomaly ({(requested ? "Windows lock requested" : $"no action in state {State}")}): {reason}");
        return requested;
    }

    /// <summary>Moves to the next status, then runs its effects. Returns false if the event is ignored.</summary>
    private bool Apply(LockEvent lockEvent)
    {
        var previous = _status;
        var next = previous.On(lockEvent);
        if (next == previous)
        {
            return false;
        }

        if (next == LockStatus.Unlocked)
        {
            _openings++;
        }

        _status = next;
        if (previous == LockStatus.Locked)
        {
            LeaveLocked(next);
        }

        if (next == LockStatus.Locked)
        {
            _log.Write("Locking.");
            Cover();
        }
        else if (next == LockStatus.WindowsLocked)
        {
            _log.Write("Windows lock confirmed.");
            _awaitingWindows.ForEach(waiting => waiting.SetResult(true));
            _awaitingWindows.Clear();

            // The user must be able to type a PIN. On failure, unlocking tries again.
            Attempt(_input.Unblock, "Input unblocking");
            Attempt(_pairing.Close, "Closing of the pairing window");
        }
        else if (next == LockStatus.Unlocked)
        {
            _log.Write($"Unlocked by {(lockEvent == LockEvent.PhoneAccepted ? "the phone" : "Windows")}.");
            Release();
        }

        return true;
    }

    private void Cover()
    {
        if (_beforeLock is not null && !Protect(_beforeLock, "Preparation of the lock"))
        {
            return;
        }

        // Each step runs even if the previous one failed: until Windows confirms its own lock, a
        // partial protection is better than none.
        _isCovered = true;

        // First: a lock without a guardian is not a lock, and the wait is bounded.
        Protect(_guardian.Arm, "Guardian");
        Protect(_session.StartWatchingDesktop, "Desktop watch");
        Protect(_input.Block, "Input blocking");
        Protect(_screen.Show, "Black screen");
        Attempt(_pairing.Close, "Closing of the pairing window");

        // Not a protection: on failure, the PC only risks falling asleep. Also after an anomaly: the
        // agents must go on while Windows protects the session.
        Attempt(_power.KeepAwake, "Sleep prevention");
    }

    private void LeaveLocked(LockStatus next)
    {
        if (next == LockStatus.WindowsLockPending)
        {
            // First: nothing below may delay it.
            Attempt(_session.RequestLock, "Windows lock request");
        }

        Attempt(_session.StopWatchingDesktop, "End of the desktop watch");
    }

    private void Release()
    {
        if (!_isCovered)
        {
            return;
        }

        _isCovered = false;

        // First: the session is already legitimately open. If the black screen then resists, ending this
        // process must not lock Windows again.
        Attempt(_guardian.Disarm, "End of the guard");
        var isHidden = Attempt(_screen.Hide, "Removal of the black screen");
        var isUnblocked = Attempt(_input.Unblock, "Input unblocking");
        Attempt(_power.AllowSleep, "End of the sleep prevention");
        if (!isHidden || !isUnblocked)
        {
            ReleaseFailed?.Invoke();
        }
    }

    /// <summary>Runs a step the lock relies on: its failure leads to the real Windows lock.</summary>
    private bool Protect(Action step, string name)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception exception)
        {
            OnAnomaly($"{name} failed: {exception}");
            return false;
        }
    }

    private bool Attempt(Action step, string name)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception exception)
        {
            _log.Write($"{name} failed: {exception}");
            return false;
        }
    }
}
