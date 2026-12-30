using WinLock.App.Overlay;
using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Appearance;

/// <summary>
/// Opens the window of the lock screen and saves its choices. If the PC locks, the black windows cover it
/// and what was being chosen is kept, but the questions it had opened are cancelled: nothing modal remains.
/// Used from the thread of the interface.
/// </summary>
internal sealed class AppearanceDialog : IDisposable
{
    private readonly LockController _controller;
    private readonly ILockScreenStore _store;
    private readonly Backdrops _backdrops;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private AppearanceForm? _form;

    /// <param name="controller">State of the lock.</param>
    /// <param name="store">Where the choices are saved.</param>
    /// <param name="backdrops">What the next lock will show.</param>
    public AppearanceDialog(LockController controller, ILockScreenStore store, Backdrops backdrops)
    {
        _controller = controller;
        _store = store;
        _backdrops = backdrops;
        _timer.Tick += (_, _) => OnTick();
    }

    /// <summary>Opens the window, or brings it back. Does nothing if the PC is locked.</summary>
    public void Open()
    {
        if (_controller.State != LockState.Unlocked)
        {
            return;
        }

        if (_form is null)
        {
            _form = new AppearanceForm(_backdrops.Chosen, FindPrimaryMonitor(), SaveAsync);
            _form.FormClosed += (_, _) =>
            {
                _timer.Stop();
                _form = null;
            };
            _form.Show();
            _timer.Start();
        }

        if (_form.WindowState == FormWindowState.Minimized)
        {
            _form.WindowState = FormWindowState.Normal;
        }

        _form.Activate();
    }

    public void Dispose()
    {
        _timer.Dispose();
        _form?.Dispose();
    }

    private static MonitorArea FindPrimaryMonitor() => MonitorArea.EnumerateAll().Find(monitor => monitor.IsPrimary);

    private void OnTick()
    {
        if (_form is null)
        {
            return;
        }

        if (_controller.State != LockState.Unlocked)
        {
            _form.CancelQuestions();
        }
        else if (FindPrimaryMonitor() is { Bounds.IsEmpty: false } monitor)
        {
            _form.Refresh(monitor);
        }
    }

    private async Task<bool> SaveAsync(SavedLockScreen lockScreen)
    {
        // Not on this thread: a slow disk would delay a lock.
        var isSaved = await Task.Run(() => _store.TrySave(lockScreen));
        if (isSaved)
        {
            _backdrops.Use(lockScreen);
        }

        return isSaved;
    }
}
