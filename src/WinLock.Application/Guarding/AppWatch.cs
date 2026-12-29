using WinLock.Domain;

namespace WinLock.Application.Guarding;

public enum GuardAction
{
    None,

    /// <summary>Ask Windows to lock the session, then decide again: a request can stay without effect.</summary>
    LockWindows,

    /// <summary>
    /// End the application. It is frozen and Windows protects the session: without this, its black
    /// screen would still cover the desktop after the PIN.
    /// </summary>
    EndApp,

    /// <summary>Nothing left to watch.</summary>
    Exit,
}

/// <summary>
/// Decisions of the guardian. It does nothing until the application arms it, which means that the black
/// screen protects the session. Not thread-safe.
/// </summary>
public sealed class AppWatch
{
    /// <summary>Time between two lock requests, until Windows confirms.</summary>
    public static readonly TimeSpan LockRetryPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Silence after which a frozen application is ended, once Windows is locked. Longer than
    /// <see cref="SilenceDetector.Limit"/>: an application that was only slow recovers, and goes on
    /// preventing sleep for the agents.
    /// </summary>
    public static readonly TimeSpan EndAfter = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;
    private readonly Func<bool> _isSessionLocked;
    private readonly SilenceDetector _silence;
    private bool _hasExited;
    private bool _isChannelClosed;
    private bool _isLockConfirmed;
    private long? _lastRequest;

    /// <param name="time">Clock.</param>
    /// <param name="isSessionLocked">What Windows says; false if it does not know.</param>
    public AppWatch(TimeProvider time, Func<bool> isSessionLocked)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(isSessionLocked);
        _time = time;
        _isSessionLocked = isSessionLocked;
        _silence = new SilenceDetector(time);
    }

    /// <summary>Whether the end of the application would leave the session open to anyone.</summary>
    public bool IsArmed { get; private set; }

    /// <summary>The application works, and says whether its end would uncover the session.</summary>
    public void OnBeat(bool isArmed)
    {
        _silence.OnBeat();
        IsArmed = isArmed;
        _isLockConfirmed = false;
        _lastRequest = null;
    }

    /// <summary>The application can no longer say anything. Its end is reported separately.</summary>
    public void OnChannelClosed() => _isChannelClosed = true;

    public void OnAppExited() => _hasExited = true;

    /// <summary>To call after each event, and several times per second while armed.</summary>
    public GuardAction Decide()
    {
        var silence = _silence.Measure();
        if (!IsArmed)
        {
            return _hasExited || _isChannelClosed ? GuardAction.Exit : GuardAction.None;
        }

        if (!_hasExited && silence < SilenceDetector.Limit)
        {
            return GuardAction.None;
        }

        // Remembered: the user may open the session before a frozen application is ended, and must not
        // see it locked again.
        _isLockConfirmed = _isLockConfirmed || _isSessionLocked();
        if (!_isLockConfirmed)
        {
            return RequestLock();
        }

        if (_hasExited)
        {
            return GuardAction.Exit;
        }

        return silence >= EndAfter ? GuardAction.EndApp : GuardAction.None;
    }

    private GuardAction RequestLock()
    {
        if (_lastRequest is { } last && _time.GetElapsedTime(last) < LockRetryPeriod)
        {
            return GuardAction.None;
        }

        _lastRequest = _time.GetTimestamp();
        return GuardAction.LockWindows;
    }
}
