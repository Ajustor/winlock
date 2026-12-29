namespace WinLock.Infrastructure.Input;

/// <summary>
/// Checks that both hooks are still there: Windows removes a slow one without telling. Any event seen by
/// a hook proves that it works, so nothing is injected while the agents or someone else use the same
/// device. Otherwise, an event is injected and must be seen.
/// </summary>
internal sealed class HookProbe : IDisposable
{
    public static readonly TimeSpan CheckPeriod = TimeSpan.FromSeconds(1);

    /// <summary>Checks without any event before the first injection.</summary>
    public const int QuietChecks = 2;

    /// <summary>Injections in a row that must be missed. One alone could be a busy machine.</summary>
    public const int MissesBeforeFailure = 3;

    private readonly InputFilter _filter;
    private readonly IProbeInjector _injector;
    private readonly Action<string> _failed;
    private readonly ITimer _timer;
    private readonly Device _keyboard = new("keyboard");
    private readonly Device _mouse = new("mouse");
    private volatile bool _isStopped;

    /// <param name="filter">Counts the events seen by the hooks.</param>
    /// <param name="injector">Injects the events.</param>
    /// <param name="time">Clock.</param>
    /// <param name="failed">Called once, from any thread, when a hook no longer sees anything.</param>
    public HookProbe(InputFilter filter, IProbeInjector injector, TimeProvider time, Action<string> failed)
    {
        _filter = filter;
        _injector = injector;
        _failed = failed;
        _timer = time.CreateTimer(_ => OnTimer(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Start() => Plan();

    /// <summary>Does not wait for a check in progress.</summary>
    public void Dispose()
    {
        _isStopped = true;
        _timer.Dispose();
    }

    /// <summary>Planned again after each check, which can last: two checks never overlap.</summary>
    private void Plan() => _timer.Change(CheckPeriod, Timeout.InfiniteTimeSpan);

    private void OnTimer()
    {
        if (_isStopped)
        {
            return;
        }

        try
        {
            Check();
        }
        catch (Exception exception)
        {
            Fail($"Hook probe: {exception}");
        }

        try
        {
            Plan();
        }
        catch (ObjectDisposedException)
        {
            // Stopped in the meantime.
        }
    }

    private void Check()
    {
        if (!_injector.CanProbe)
        {
            _keyboard.Reset();
            _mouse.Reset();
            return;
        }

        Check(_keyboard, ref _filter.Counters.KeyboardEvents, _injector.InjectKey);
        Check(_mouse, ref _filter.Counters.MouseEvents, _injector.InjectMove);
    }

    private void Check(Device device, ref long events, Action inject)
    {
        if (device.Observe(Interlocked.Read(ref events)) && !_isStopped)
        {
            inject();
        }

        if (device.Misses >= MissesBeforeFailure)
        {
            Fail($"The {device.Name} hook no longer sees anything.");
        }
    }

    private void Fail(string reason)
    {
        if (!_isStopped)
        {
            _isStopped = true;
            _failed(reason);
        }
    }

    private sealed class Device(string name)
    {
        private long _seen;
        private int _quiet;
        private bool _isAwaited;

        public string Name { get; } = name;

        public int Misses { get; private set; }

        /// <returns>True if an event must be injected now.</returns>
        public bool Observe(long seen)
        {
            if (seen != _seen)
            {
                _seen = seen;
                Reset();
                return false;
            }

            if (_isAwaited)
            {
                Misses++;
            }

            _isAwaited = ++_quiet >= QuietChecks;
            return _isAwaited;
        }

        public void Reset()
        {
            _quiet = 0;
            _isAwaited = false;
            Misses = 0;
        }
    }
}
