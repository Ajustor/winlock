namespace WinLock.Domain;

/// <summary>
/// Refuses every attempt for a while after too many signature failures.
/// One instance is shared by all connections; it is thread-safe.
/// </summary>
public sealed class FailureLimiter
{
    public const int MaxFailures = 5;

    public static readonly TimeSpan BlockDuration = TimeSpan.FromSeconds(60);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private int _failures;
    private long _blockedAt;

    public FailureLimiter(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
    }

    public bool IsBlocked
    {
        get
        {
            lock (_lock)
            {
                return IsBlockedCore();
            }
        }
    }

    public void RecordFailure()
    {
        lock (_lock)
        {
            // A failure during the block neither extends it nor counts for the next one.
            if (!IsBlockedCore() && ++_failures == MaxFailures)
            {
                _blockedAt = _time.GetTimestamp();
            }
        }
    }

    /// <summary>
    /// Clears the failures. Returns false, changing nothing, if a concurrent attempt has triggered
    /// the block in the meantime: the success must then be refused.
    /// </summary>
    public bool TryRecordSuccess()
    {
        lock (_lock)
        {
            if (IsBlockedCore())
            {
                return false;
            }

            _failures = 0;
            return true;
        }
    }

    private bool IsBlockedCore()
    {
        if (_failures < MaxFailures)
        {
            return false;
        }

        if (_time.GetElapsedTime(_blockedAt) < BlockDuration)
        {
            return true;
        }

        _failures = 0;
        return false;
    }
}
