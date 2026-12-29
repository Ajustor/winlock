using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>Fenêtre invisible qui reçoit Raw Input, les notifications de session et d'alimentation, et les bascules de bureau.</summary>
internal sealed unsafe class SessionWindow : NativeWindow, IDisposable
{
    private const int MessageInput = 0x00FF;
    private const int MessagePowerBroadcast = 0x0218;
    private const int MessageSessionChange = 0x02B1;
    private const int SessionLock = 7;
    private const int SessionUnlock = 8;

    private static SessionWindow? s_current;

    private readonly SpikeLog _log;
    private readonly nint _switchHook;
    private readonly nint _foregroundHook;

    public SessionWindow(SpikeLog log)
    {
        _log = log;
        s_current = this;
        CreateHandle(new CreateParams { Caption = "WinLock.Spike.Session" });
        RawInput = new RawInputMonitor(Handle, log);

        if (!NativeMethods.WTSRegisterSessionNotification(Handle, 0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "WTSRegisterSessionNotification a échoué.");
        }

        _switchHook = Watch(NativeMethods.EVENT_SYSTEM_DESKTOPSWITCH, "EVENT_SYSTEM_DESKTOPSWITCH");
        _foregroundHook = Watch(NativeMethods.EVENT_SYSTEM_FOREGROUND, "EVENT_SYSTEM_FOREGROUND");
    }

    public event Action? DesktopSwitched;

    public event Action? SessionLocked;

    public event Action? SessionUnlocked;

    public RawInputMonitor RawInput { get; }

    public void Dispose()
    {
        s_current = null;
        _ = NativeMethods.UnhookWinEvent(_switchHook);
        _ = NativeMethods.UnhookWinEvent(_foregroundHook);
        _ = NativeMethods.WTSUnRegisterSessionNotification(Handle);
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case MessageInput:
                RawInput.OnInput(m.LParam);
                break;
            case MessageSessionChange:
                OnSessionChange((int)m.WParam);
                break;
            case MessagePowerBroadcast:
                _log.Write($"WM_POWERBROADCAST 0x{(int)m.WParam:X}");
                break;
            default:
                break;
        }

        base.WndProc(ref m);
    }

    protected override void OnThreadException(Exception e) => DeadMan.Crash(_log, e);

    private nint Watch(uint eventId, string name)
    {
        var hook = NativeMethods.SetWinEventHook(eventId, eventId, 0, &OnWinEvent, 0, 0, 0);
        if (hook == 0)
        {
            _log.Write($"SetWinEventHook({name}) a échoué.");
        }

        return hook;
    }

    private void OnSessionChange(int reason)
    {
        var name = reason switch
        {
            SessionLock => "WTS_SESSION_LOCK",
            SessionUnlock => "WTS_SESSION_UNLOCK",
            _ => $"WTS {reason}",
        };
        _log.Write($"Session : {name}");
        if (reason == SessionLock)
        {
            SessionLocked?.Invoke();
        }
        else if (reason == SessionUnlock)
        {
            SessionUnlocked?.Invoke();
        }
    }

    [UnmanagedCallersOnly]
    private static void OnWinEvent(nint hook, uint eventId, nint window, int objectId, int childId, uint thread, uint time)
    {
        if (s_current is not { } current)
        {
            return;
        }

        if (eventId == NativeMethods.EVENT_SYSTEM_DESKTOPSWITCH)
        {
            current._log.Write("EVENT_SYSTEM_DESKTOPSWITCH");
            current.DesktopSwitched?.Invoke();
        }
        else
        {
            current._log.Write($"Premier plan : {WindowInfo.Describe(window)}");
        }
    }
}
