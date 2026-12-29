using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Session;

/// <summary>
/// Repeats the lock request until Windows confirms it. A request made while the secure desktop is
/// shown is accepted, but can stay without effect.
/// </summary>
/// <param name="time">Clock.</param>
/// <param name="lockWorkStation">Returns 0, or the error code.</param>
/// <param name="log">Diagnostic log.</param>
internal sealed class WindowsLockRequest(TimeProvider time, Func<int> lockWorkStation, IEventLog log)
{
    public static readonly TimeSpan RetryPeriod = TimeSpan.FromMilliseconds(500);

    private const int LoggedAttempts = 5;

    private volatile bool _isPending;
    private bool _isSessionLocked;
    private int _attempts;
    private long _lastAttempt;

    public bool IsPending => _isPending;

    /// <summary>From any thread. Everything else is called by the session thread.</summary>
    public void Request() => _isPending = true;

    public void OnSessionLocked()
    {
        _isSessionLocked = true;
        Complete();
    }

    public void OnSessionUnlocked() => _isSessionLocked = false;

    /// <summary>To call at least every <see cref="RetryPeriod"/> while <see cref="IsPending"/>.</summary>
    public void Tick()
    {
        if (!_isPending)
        {
            return;
        }

        if (_isSessionLocked)
        {
            // Windows got there first: asking again would lock the session once more after the PIN.
            Complete();
            return;
        }

        if (_attempts > 0 && time.GetElapsedTime(_lastAttempt) < RetryPeriod)
        {
            return;
        }

        _attempts++;
        _lastAttempt = time.GetTimestamp();
        var error = lockWorkStation();

        // If a policy forbids the lock, this goes on for hours: do not flood the log.
        if (_attempts <= LoggedAttempts || _attempts % 1000 == 0)
        {
            log.Write($"Windows lock, request {_attempts}: {(error == 0 ? "accepted" : $"refused, error {error}")}.");
        }
    }

    private void Complete()
    {
        _isPending = false;
        _attempts = 0;
    }
}
