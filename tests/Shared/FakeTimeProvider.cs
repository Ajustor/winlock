namespace WinLock.TestSupport;

/// <summary>Clock moved by hand. Due timers fire synchronously inside <see cref="Advance"/>.</summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private long _now = 1_000_000;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>When false, timers never fire: simulates a late timer.</summary>
    public bool TimersEnabled { get; set; } = true;

    public override long GetTimestamp() => Interlocked.Read(ref _now);

    // The rules must not depend on the wall clock, which the user or NTP can change.
    public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("Wall clock used.");

    public void Advance(TimeSpan duration)
    {
        Interlocked.Add(ref _now, duration.Ticks);
        if (TimersEnabled)
        {
            foreach (var timer in _timers.ToArray())
            {
                timer.FireIfDue();
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    private sealed class FakeTimer(FakeTimeProvider time, TimerCallback callback, object? state) : ITimer
    {
        private long? _dueAt;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : time.GetTimestamp() + dueTime.Ticks;
            return true;
        }

        public void FireIfDue()
        {
            if (_dueAt <= time.GetTimestamp())
            {
                _dueAt = null;
                callback(state);
            }
        }

        public void Dispose() => _dueAt = null;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
