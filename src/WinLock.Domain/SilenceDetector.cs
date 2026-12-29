namespace WinLock.Domain;

/// <summary>
/// Measures how long the other process has said nothing. Both the application and its guardian use it.
/// Not thread-safe.
/// </summary>
public sealed class SilenceDetector
{
    /// <summary>How often each process proves that it works.</summary>
    public static readonly TimeSpan BeatPeriod = TimeSpan.FromSeconds(1);

    /// <summary>From here on, the other process is considered lost.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    /// <summary>
    /// A measure that comes this late means that this process did not run either: sleep, or a machine
    /// too busy to tell. The clock goes on during sleep, so the time in between proves nothing.
    /// </summary>
    public static readonly TimeSpan PauseThreshold = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time;
    private long _lastBeat;
    private long _lastMeasure;

    public SilenceDetector(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _lastBeat = _lastMeasure = time.GetTimestamp();
    }

    /// <summary>The other process has just proved that it works.</summary>
    public void OnBeat() => _lastBeat = _time.GetTimestamp();

    /// <summary>
    /// Silence so far. To call more often than <see cref="PauseThreshold"/>: after a longer gap, the
    /// other process gets the whole <see cref="Limit"/> again.
    /// </summary>
    public TimeSpan Measure()
    {
        var now = _time.GetTimestamp();
        if (_time.GetElapsedTime(_lastMeasure, now) > PauseThreshold)
        {
            _lastBeat = now;
        }

        _lastMeasure = now;
        return _time.GetElapsedTime(_lastBeat, now);
    }
}
