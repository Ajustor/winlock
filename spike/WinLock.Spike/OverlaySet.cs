namespace WinLock.Spike;

/// <summary>Une fenêtre noire par moniteur, remise au premier plan et recréée si les moniteurs changent.</summary>
internal sealed class OverlaySet : IDisposable
{
    private readonly SpikeLog _log;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private readonly HashSet<(nint Window, bool Stays)> _reportedAbove = [];
    private List<MonitorArea> _monitors;
    private List<OverlayWindow> _windows;
    private int _shownSeconds;

    public OverlaySet(SpikeLog log)
    {
        _log = log;
        _monitors = Monitors.Enumerate();
        if (_monitors.Count == 0)
        {
            throw new InvalidOperationException("Aucun moniteur : impossible de couvrir l'écran.");
        }

        _windows = Create(_monitors);
        _timer.Tick += (_, _) => Tick();
    }

    public OverlayWindow Primary => _windows.Find(window => window.Monitor.IsPrimary) ?? _windows[0];

    public void Show()
    {
        _windows.ForEach(window => window.Show());
        _log.Write($"Écran noir affiché sur {_windows.Count} moniteur(s).");
        _timer.Start();
    }

    public void Dispose()
    {
        _timer.Dispose();
        _windows.ForEach(window => window.Dispose());
    }

    private List<OverlayWindow> Create(List<MonitorArea> monitors) =>
        monitors.ConvertAll(monitor => new OverlayWindow(monitor, _log));

    private void Tick()
    {
        RecreateIfMonitorsChanged();

        var own = _windows.ConvertAll(window => window.Handle);
        foreach (var window in _windows)
        {
            var before = WindowInfo.VisibleAbove(window.Handle, own);
            if (!window.BringToTop())
            {
                _log.Write($"Écran noir mal placé sur {window.Monitor.Device} : nouvel affichage.");
                window.Show();
            }

            if (before.Count > 0)
            {
                Report(before, WindowInfo.VisibleAbove(window.Handle, own));
            }
        }

        if (DeadMan.RemainingSeconds != _shownSeconds)
        {
            _shownSeconds = DeadMan.RemainingSeconds;
            Primary.Refresh();
        }
    }

    private void RecreateIfMonitorsChanged()
    {
        var current = Monitors.Enumerate();
        if (current.Count == 0 || current.SequenceEqual(_monitors))
        {
            return;
        }

        _log.Write($"Moniteurs modifiés ({_monitors.Count} -> {current.Count}) : écran noir recréé.");
        var old = _windows;
        _windows = Create(current);
        _monitors = current;
        _windows.ForEach(window => window.Show());
        old.ForEach(window => window.Dispose());
    }

    private void Report(List<nint> before, List<nint> after)
    {
        foreach (var window in before)
        {
            var stays = after.Contains(window);
            if (_reportedAbove.Add((window, stays)))
            {
                var outcome = stays ? "RESTE au-dessus après remise au premier plan" : "repassée dessous";
                _log.Write($"Fenêtre au-dessus de l'écran noir, {outcome} : {WindowInfo.Describe(window)}");
            }
        }
    }
}
