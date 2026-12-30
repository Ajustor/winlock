using WinLock.Application.Appearance;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Overlay;

/// <summary>
/// Backdrop of each monitor, made in the background as soon as the choices or the monitors change. A lock
/// only takes what is ready: it never waits, reads a file nor decodes a picture. Used from the thread of the
/// windows only, which alone touches the pictures once they are made.
/// </summary>
/// <param name="ui">Thread of the windows.</param>
/// <param name="findMonitors">Current monitors.</param>
/// <param name="hasCountdown">Whether a debug build adds its line.</param>
/// <param name="log">Diagnostic log.</param>
internal sealed class Backdrops(UiThread ui, Func<List<MonitorArea>> findMonitors, bool hasCountdown, IEventLog log) : IDisposable
{
    /// <summary>For all the monitors together: one 8K or four 4K monitors, 133 MB. The others stay black.</summary>
    public const long MaxPixels = 7680L * 4320;

    private readonly Dictionary<Screen, Backdrop> _ready = [];
    private Backdrop _plain = Backdrop.Default;
    private SavedLockScreen? _next;
    private CancellationTokenSource? _making;
    private bool _isHeld;
    private bool _isPictureUnusable;
    private bool _isFailureReported;
    private bool _isDisposed;

    /// <summary>What distinguishes one backdrop from another.</summary>
    private readonly record struct Screen(Size Size, uint Dpi)
    {
        public long Pixels => (long)Size.Width * Size.Height;
    }

    /// <summary>New backdrops can replace the black ones.</summary>
    public event Action? Ready;

    /// <summary>Choices in effect, or that will be after the current lock.</summary>
    public SavedLockScreen Chosen => _next ?? Current;

    private SavedLockScreen Current { get; set; } = SavedLockScreen.Default;

    /// <summary>Applies the choices at the next lock: not to the one in progress.</summary>
    public void Use(SavedLockScreen lockScreen)
    {
        if (_isHeld)
        {
            _next = lockScreen;
            return;
        }

        _making?.Cancel();
        _making = null;
        Clear();
        _isPictureUnusable = false;
        _isFailureReported = false;
        Current = lockScreen;
        _plain = Backdrop.Plain(lockScreen.Settings);
        Prepare();
    }

    /// <summary>The lock starts. Does nothing if it had already started.</summary>
    public void Hold() => _isHeld = true;

    /// <summary>The lock is over.</summary>
    public void Release()
    {
        _isHeld = false;
        if (_next is { } next)
        {
            _next = null;
            Use(next);
        }
    }

    /// <summary>Never throws nor waits. Black, with its text, if the picture of this monitor is not ready.</summary>
    public Backdrop For(MonitorArea monitor) => _ready.GetValueOrDefault(ToScreen(monitor), _plain);

    /// <summary>
    /// Starts making what the current monitors still need, and drops what they no longer need. Never throws
    /// nor waits.
    /// </summary>
    public void Prepare()
    {
        try
        {
            if (_making is not null || _isPictureUnusable || _isDisposed)
            {
                // The end of the current work calls this method again.
                return;
            }

            var needed = FindNeeded();
            foreach (var unused in _ready.Keys.Except(needed).ToList())
            {
                _ready.Remove(unused, out var backdrop);
                backdrop?.Dispose();
            }

            Screen[] missing = [.. needed.Except(_ready.Keys)];
            if (missing.Length > 0)
            {
                Start(missing);
            }
        }
        catch (Exception exception)
        {
            log.Write($"Lock screen picture not prepared: {exception}");
        }
    }

    /// <summary>The black screen was painted instead. Written once for each choice: it would come back every minute.</summary>
    public void ReportPaintFailure(Exception exception)
    {
        if (!_isFailureReported)
        {
            _isFailureReported = true;
            log.Write($"Lock screen painted in black instead: {exception}");
        }
    }

    public void Dispose()
    {
        _isDisposed = true;
        _making?.Cancel();
        Clear();
    }

    private static Screen ToScreen(MonitorArea monitor) => new(monitor.Bounds.Size, monitor.Dpi);

    private void Clear()
    {
        foreach (var backdrop in _ready.Values)
        {
            backdrop.Dispose();
        }

        _ready.Clear();
    }

    /// <summary>The primary monitor first, within the limit.</summary>
    private List<Screen> FindNeeded()
    {
        var needed = new List<Screen>();
        if (Current.Settings.Background != LockScreenBackground.Picture || Current.Picture.IsEmpty)
        {
            return needed;
        }

        var total = 0L;
        foreach (var monitor in findMonitors().OrderByDescending(monitor => monitor.IsPrimary))
        {
            var screen = ToScreen(monitor);
            if ((monitor.IsPrimary || Current.Settings.OtherMonitors == OtherMonitors.SameBackground)
                && !needed.Contains(screen)
                && total + screen.Pixels <= MaxPixels)
            {
                needed.Add(screen);
                total += screen.Pixels;
            }
        }

        return needed;
    }

    private void Start(Screen[] missing)
    {
        var making = new CancellationTokenSource();
        _making = making;
        var (settings, picture) = Current;
        _ = Task.Run(() =>
        {
            var made = new Dictionary<Screen, Backdrop>();
            Exception? failure = null;
            try
            {
                Make(settings, picture, missing, made, making.Token);
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            ui.Post(() => OnMade(making, made, failure));
        });
    }

    private void Make(
        LockScreenSettings settings,
        ReadOnlyMemory<byte> picture,
        Screen[] missing,
        Dictionary<Screen, Backdrop> made,
        CancellationToken cancellation)
    {
        if (!SavedLockScreen.IsPicture(picture.Span) || !PictureHeader.TryRead(picture.Span, out var header))
        {
            throw new ArgumentException("Not a picture made by WinLock.");
        }

        var source = PixelImage.Decode(picture.ToArray(), header, SavedLockScreen.MaxPictureSide);
        foreach (var screen in missing)
        {
            cancellation.ThrowIfCancellationRequested();
            made.Add(screen, Backdrop.WithPicture(
                settings,
                source.Cover(screen.Size),
                Backdrop.CreateSample(source, screen.Size),
                screen.Size,
                screen.Dpi,
                hasCountdown));
        }
    }

    private void OnMade(CancellationTokenSource making, Dictionary<Screen, Backdrop> made, Exception? failure)
    {
        making.Dispose();
        if (making != _making || _isDisposed)
        {
            // Other choices were made in the meantime.
            foreach (var backdrop in made.Values)
            {
                backdrop.Dispose();
            }

            return;
        }

        _making = null;
        foreach (var (screen, backdrop) in made)
        {
            _ready.Add(screen, backdrop);
        }

        if (failure is not null)
        {
            // Not tried again before other choices: the result would be the same.
            _isPictureUnusable = true;
            log.Write($"Lock screen picture unusable, black background instead: {failure}");
        }

        Ready?.Invoke();

        // The monitors may have changed again.
        Prepare();
    }
}
