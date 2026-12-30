using Microsoft.Win32;
using WinLock.Application.Ports;

namespace WinLock.App.Overlay;

/// <summary>
/// One window per monitor, brought back to the top regularly and rebuilt when the monitors change. The
/// public methods can be called from any thread but that of the windows.
/// </summary>
internal sealed class LockScreen : ILockScreen, IDisposable
{
    private static readonly TimeSpan ShowTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HideTimeout = TimeSpan.FromSeconds(5);

    private readonly UiThread _ui;
    private readonly Backdrops _backdrops;
    private readonly Func<int?> _releaseIn;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };

    // Only used by the thread of the windows.
    private List<OverlayWindow> _windows = [];
    private List<MonitorArea> _monitors = [];
    private OverlayWindow? _primary;
    private (int Minute, int? ReleaseIn) _painted;
    private bool _isFailureReported;

    /// <param name="ui">Thread of the windows, which must be the current one.</param>
    /// <param name="backdrops">What the windows show. Belongs to the same thread.</param>
    /// <param name="releaseIn">Seconds before the automatic release of a debug build.</param>
    public LockScreen(UiThread ui, Backdrops backdrops, Func<int?> releaseIn)
    {
        _ui = ui;
        _backdrops = backdrops;
        _releaseIn = releaseIn;
        _timer.Tick += (_, _) => Refresh();
        _backdrops.Ready += RepaintAll;

        // A new size of monitor must be ready before the next lock.
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public event Action<string>? Failed;

    public void Show() => _ui.Invoke(
        () =>
        {
            _isFailureReported = false;
            _backdrops.Hold();
            try
            {
                Rebuild();
            }
            finally
            {
                // Even after a failure: the next tick may cover the missing monitor.
                _timer.Start();
            }
        },
        ShowTimeout);

    public void Hide() => _ui.Invoke(Clear, HideTimeout);

    /// <summary>From the thread of the windows, once the application is allowed to quit.</summary>
    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _backdrops.Ready -= RepaintAll;
        Clear();
        _timer.Dispose();
    }

    private void Clear()
    {
        _timer.Stop();
        _windows.ForEach(window => window.Dispose());
        _windows = [];
        _monitors = [];
        _primary = null;
        _backdrops.Release();
    }

    private void RepaintAll() => _windows.ForEach(window => window.Repaint());

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => _ui.Post(_backdrops.Prepare);

    private void Refresh()
    {
        if (!_timer.Enabled)
        {
            // Posted by a window that is no longer shown.
            return;
        }

        // Independent steps: the windows that exist must stay on top even if one is missing.
        Try(Rebuild);
        _windows.ForEach(window => Try(window.BringToTop));

        var content = (DateTime.Now.Minute, _releaseIn());
        if (content != _painted)
        {
            _painted = content;
            _primary?.Repaint();
        }
    }

    private void Try(Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            // Four times per second: once is enough to get the Windows lock.
            if (!_isFailureReported)
            {
                _isFailureReported = true;
                Failed?.Invoke($"Black screen: {exception}");
            }
        }
    }

    /// <summary>Matches the windows to the monitors. The previous windows go away only after the new ones are shown.</summary>
    private void Rebuild()
    {
        var monitors = MonitorArea.EnumerateAll();
        if (monitors.Count == 0)
        {
            // Every monitor was just unplugged, or turned off: keep what exists.
            if (_windows.Count == 0)
            {
                throw new InvalidOperationException("No monitor to cover.");
            }

            return;
        }

        if (monitors.SequenceEqual(_monitors))
        {
            return;
        }

        var windows = new List<OverlayWindow>();
        OverlayWindow? primary = null;
        var errors = new List<Exception>();
        foreach (var monitor in monitors)
        {
            try
            {
                var window = new OverlayWindow(monitor, _backdrops, _releaseIn);
                windows.Add(window);
                window.DisplayChanged += () => _ui.Post(Refresh);
                window.Show();
                primary = monitor.IsPrimary ? window : primary;
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        if (errors.Count == 0)
        {
            var previous = _windows;
            (_windows, _monitors, _primary) = (windows, monitors, primary);
            previous.ForEach(window => window.Dispose());

            // Only now that everything is covered, and elsewhere: the windows are repainted when it is ready.
            _backdrops.Prepare();
            return;
        }

        // Keep what covers something. The monitors are not recorded, so the next tick tries again.
        if (_windows.Count == 0)
        {
            (_windows, _primary) = (windows, primary);
        }
        else
        {
            windows.ForEach(window => window.Dispose());
        }

        throw new AggregateException("Some monitors are not covered.", errors);
    }
}
