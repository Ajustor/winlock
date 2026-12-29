namespace WinLock.App.Tray;

/// <summary>
/// Hidden window that receives the global shortcut Ctrl+Alt+Shift+L. Its keys are still down when the
/// lock starts: the input blocker lets their releases pass.
/// </summary>
internal sealed class ShortcutWindow : NativeWindow, IDisposable
{
    private const int MessageClose = 0x0010;
    private const int MessageHotKey = 0x0312;
    private const int HotKeyId = 1;

    private readonly Action _pressed;

    /// <param name="pressed">Called for each press, without auto-repeat.</param>
    public ShortcutWindow(Action pressed)
    {
        _pressed = pressed;
        CreateHandle(new CreateParams());
    }

    /// <summary>Returns false if another program uses the shortcut.</summary>
    public bool TryRegister() => NativeMethods.RegisterHotKey(
        Handle,
        HotKeyId,
        NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
        'L');

    public void Dispose()
    {
        // Fails if the registration failed.
        _ = NativeMethods.UnregisterHotKey(Handle, HotKeyId);
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case MessageHotKey:
                _pressed();
                break;
            case MessageClose:
                break;
            default:
                base.WndProc(ref m);
                break;
        }
    }

    protected override void OnThreadException(Exception e) =>
        System.Windows.Forms.Application.OnThreadException(e);
}
