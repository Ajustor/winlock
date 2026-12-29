using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Tray;

/// <summary>Notification icon, its menu and the global shortcut. Lives until the user quits.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private readonly LockController _controller;
    private readonly IPairingStore _store;
    private readonly IEventLog _log;
    private readonly PadlockIcon _icon = new(SystemInformation.SmallIconSize.Width);
    private readonly ContextMenuStrip _menu = new();
    private readonly NotifyIcon _notifyIcon;
    private readonly ShortcutWindow _shortcut;
    private bool _isAsking;

    public TrayApplication(LockController controller, IPairingStore store, IEventLog log)
    {
        _controller = controller;
        _store = store;
        _log = log;

        _menu.Items.Add("Verrouiller", null, (_, _) => RequestLock());
        _menu.Items.Add(new ToolStripMenuItem("Associer un téléphone") { Enabled = false });
        var quit = _menu.Items.Add("Quitter", null, OnQuit);
        _menu.Opening += (_, _) => quit.Enabled = _controller.State == LockState.Unlocked;

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon.Icon,
            Text = "WinLock",
            ContextMenuStrip = _menu,
            Visible = true,
        };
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

    private bool IsPhonePaired()
    {
        try
        {
            return _store.Load().Phone is not null;
        }
        catch (PairingStoreException exception)
        {
            // No phone can unlock with an unreadable configuration.
            _log.Write($"Configuration unreadable when locking: {exception.Message}");
            return false;
        }
    }

    private async void OnQuit(object? sender, EventArgs e)
    {
        // The menu may be older than a lock already requested: only the controller decides.
        if (await _controller.StopAsync())
        {
            ExitThread();
        }
    }
}
