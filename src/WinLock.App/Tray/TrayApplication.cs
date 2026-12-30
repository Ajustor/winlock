using WinLock.App.Appearance;
using WinLock.App.Pairing;
using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Domain;

namespace WinLock.App.Tray;

/// <summary>Notification icon, its menu and the global shortcut. Lives until the user quits.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private readonly LockController _controller;
    private readonly IPairingStore _store;
    private readonly PairingDialog _pairing;
    private readonly PhoneWatcher _watcher;
    private readonly IEventLog _log;
    private readonly PadlockIcon _icon = new(SystemInformation.SmallIconSize.Width);
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _presence;
    private readonly NotifyIcon _notifyIcon;
    private readonly ShortcutWindow _shortcut;
    private bool _isAsking;

    public TrayApplication(
        LockController controller,
        IPairingStore store,
        PairingDialog pairing,
        PhoneWatcher watcher,
        AppearanceDialog appearance,
        IEventLog log)
    {
        _controller = controller;
        _store = store;
        _pairing = pairing;
        _watcher = watcher;
        _log = log;

        _menu.Items.Add("Verrouiller", null, (_, _) => RequestLock());
        var pair = _menu.Items.Add(Dialogs.PairMenuEntry, null, OnPair);
        _presence = new ToolStripMenuItem(Dialogs.PresenceMenuEntry, null, (_, _) => OnPresence());
        _menu.Items.Add(_presence);
        var lockScreen = _menu.Items.Add(Dialogs.LockScreenMenuEntry, null, (_, _) => appearance.Open());
        var quit = _menu.Items.Add("Quitter", null, OnQuit);

        // Needed to say why the setting is not available.
        _menu.ShowItemToolTips = true;
        _menu.Opening += (_, _) =>
        {
            pair.Enabled = lockScreen.Enabled = quit.Enabled = _controller.State == LockState.Unlocked;
            ShowPresence();
        };

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon.Icon,
            ContextMenuStrip = _menu,
            Visible = true,
        };
        UpdateTooltip();
        _pairing.Paired += UpdateTooltip;
        _shortcut = new ShortcutWindow(RequestLock);
    }

    public void RegisterShortcut()
    {
        if (!_shortcut.TryRegister())
        {
            _log.Write("The shortcut is already used by another program.");
            Dialogs.ShowShortcutUnavailable();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pairing.Paired -= UpdateTooltip;
            _shortcut.Dispose();
            _notifyIcon.Dispose();
            _menu.Dispose();
            _icon.Dispose();
        }

        base.Dispose(disposing);
    }

    private void RequestLock()
    {
        // The shortcut also works while the question is displayed.
        if (_isAsking || _controller.State != LockState.Unlocked)
        {
            return;
        }

        if (!IsPhonePaired())
        {
            _isAsking = true;
            try
            {
                if (!Dialogs.ConfirmLockWithoutPhone())
                {
                    return;
                }
            }
            finally
            {
                _isAsking = false;
            }
        }

        _ = _controller.LockAsync();
    }

    /// <summary>Read again each time: the phone may have been recognised since.</summary>
    private void ShowPresence()
    {
        var choice = PresenceChoice.From(TryLoad());
        _presence.Enabled = choice.IsAvailable;
        _presence.Checked = choice.IsChecked;
        _presence.ToolTipText = choice.Explanation;
    }

    private void OnPresence()
    {
        try
        {
            // What was displayed decides: the click asks for the opposite.
            _watcher.SetEnabled(!_presence.Checked);
        }
        catch (PairingStoreException exception)
        {
            _log.Write($"Setting not saved: {exception.Message}");
            Dialogs.ShowSettingNotSaved();
        }
    }

    private void UpdateTooltip() => _notifyIcon.Text = Dialogs.TrayTooltip(IsPhonePaired());

    /// <summary>No phone can unlock with an unreadable configuration.</summary>
    private bool IsPhonePaired() => TryLoad()?.Phone is not null;

    /// <summary>Null if the configuration is unreadable.</summary>
    private PairingState? TryLoad()
    {
        try
        {
            return _store.Load();
        }
        catch (PairingStoreException exception)
        {
            _log.Write($"Configuration unreadable: {exception.Message}");
            return null;
        }
    }

    private async void OnPair(object? sender, EventArgs e) => await _pairing.OpenAsync();

    private async void OnQuit(object? sender, EventArgs e)
    {
        // The menu may be older than a lock already requested: only the controller decides.
        if (await _controller.StopAsync())
        {
            ExitThread();
        }
    }
}
