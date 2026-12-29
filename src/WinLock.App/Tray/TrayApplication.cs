using WinLock.App.Pairing;
using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Tray;

/// <summary>Notification icon, its menu and the global shortcut. Lives until the user quits.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private readonly LockController _controller;
    private readonly IPairingStore _store;
    private readonly PairingDialog _pairing;
    private readonly IEventLog _log;
    private readonly PadlockIcon _icon = new(SystemInformation.SmallIconSize.Width);
    private readonly ContextMenuStrip _menu = new();
    private readonly NotifyIcon _notifyIcon;
    private readonly ShortcutWindow _shortcut;
    private bool _isAsking;

    public TrayApplication(LockController controller, IPairingStore store, PairingDialog pairing, IEventLog log)
    {
        _controller = controller;
        _store = store;
        _pairing = pairing;
        _log = log;

        _menu.Items.Add("Verrouiller", null, (_, _) => RequestLock());
        var pair = _menu.Items.Add(Dialogs.PairMenuEntry, null, OnPair);
        var quit = _menu.Items.Add("Quitter", null, OnQuit);
        _menu.Opening += (_, _) => pair.Enabled = quit.Enabled = _controller.State == LockState.Unlocked;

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

    private void UpdateTooltip() => _notifyIcon.Text = Dialogs.TrayTooltip(IsPhonePaired());

    private bool IsPhonePaired()
    {
        try
        {
            return _store.Load().Phone is not null;
        }
        catch (PairingStoreException exception)
        {
            // No phone can unlock with an unreadable configuration.
            _log.Write($"Configuration unreadable: {exception.Message}");
            return false;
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
