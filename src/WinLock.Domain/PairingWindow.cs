using System.Diagnostics.CodeAnalysis;

namespace WinLock.Domain;

/// <summary>
/// Period during which a phone may be paired. Opened by the PC user, never by the phone.
/// The owner must close it when the PC gets locked. Thread-safe.
/// </summary>
public sealed class PairingWindow
{
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private Opening? _opening;

    public PairingWindow(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
    }

    public bool IsOpen
    {
        get
        {
            lock (_lock)
            {
                return _opening is not null && IsCurrent(_opening);
            }
        }
    }

    /// <summary>Zero if the window is closed.</summary>
    public TimeSpan Remaining
    {
        get
        {
            lock (_lock)
            {
                return _opening is not null && IsCurrent(_opening)
                    ? Duration - _time.GetElapsedTime(_opening.OpenedAt)
                    : TimeSpan.Zero;
            }
        }
    }

    /// <summary>Opens a new window; a request started in the previous one can no longer succeed.</summary>
    public void Open() => Replace(new Opening(_time));

    public void Close() => Replace(null);

    /// <summary>Reserves the window for one request. Fails if it is closed or already reserved.</summary>
    public bool TryBegin([NotNullWhen(true)] out Request? request)
    {
        lock (_lock)
        {
            if (_opening is null || !IsCurrent(_opening) || _opening.IsReserved)
            {
                request = null;
                return false;
            }

            _opening.IsReserved = true;
            request = new Request(this, _opening);
            return true;
        }
    }

    private bool IsCurrent(Opening opening) =>
        ReferenceEquals(opening, _opening) && _time.GetElapsedTime(opening.OpenedAt) < Duration;

    private void Replace(Opening? next)
    {
        Opening? previous;
        lock (_lock)
        {
            previous = _opening;
            _opening = next;
        }

        // Outside the lock: cancelling runs the callbacks of whoever is waiting for the user.
        previous?.Dispose();
    }

    private bool TryClose(Opening opening)
    {
        lock (_lock)
        {
            if (!IsCurrent(opening))
            {
                return false;
            }

            _opening = null;
        }

        opening.Dispose();
        return true;
    }

    private void Release(Opening opening)
    {
        lock (_lock)
        {
            opening.IsReserved = false;
        }
    }

    /// <summary>One pairing request. Disposing it lets another request use the window.</summary>
    public sealed class Request : IDisposable
    {
        private readonly PairingWindow _window;
        private readonly Opening _opening;
        private bool _disposed;

        internal Request(PairingWindow window, Opening opening)
        {
            _window = window;
            _opening = opening;
            WindowClosed = opening.Closed;
        }

        /// <summary>Cancelled when the window closes or expires.</summary>
        public CancellationToken WindowClosed { get; }

        /// <summary>
        /// Closes the window on behalf of this request. Returns false if it was already closed or
        /// expired: the request must then be refused.
        /// </summary>
        public bool TryClose() => _window.TryClose(_opening);

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _window.Release(_opening);
            }
        }
    }

    internal sealed class Opening : IDisposable
    {
        private readonly CancellationTokenSource _closed;

        public Opening(TimeProvider time)
        {
            OpenedAt = time.GetTimestamp();
            _closed = new CancellationTokenSource(Duration, time);
            Closed = _closed.Token;
        }

        public long OpenedAt { get; }

        public CancellationToken Closed { get; }

        public bool IsReserved { get; set; }

        /// <summary>Cancels <see cref="Closed"/>, then frees the timer.</summary>
        public void Dispose()
        {
            _closed.Cancel();
            _closed.Dispose();
        }
    }
}
