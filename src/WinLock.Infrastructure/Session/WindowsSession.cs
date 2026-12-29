using System.ComponentModel;
using System.Runtime.InteropServices;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Session;

/// <summary>
/// Watches the session and requests the Windows lock from one dedicated thread, so that the way out
/// does not depend on the user interface.
/// </summary>
public sealed unsafe class WindowsSession : IWindowsSession, IDisposable
{
    private const string ClassName = "WinLock.Session";
    private const uint PollMilliseconds = 100;

    // The callbacks are static, and only one session is watched.
    private static volatile WindowsSession? s_current;

    private readonly IEventLog _log;
    private readonly WindowsLockRequest _lockRequest;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEventSlim _ready = new();
    private readonly Queue<int> _notifications = [];
    private Exception? _startError;
    private volatile bool _stopping;
    private volatile bool _isWatching;
    private volatile bool _desktopSwitched;
    private nint _window;
    private nint _switchHook;

    public WindowsSession(TimeProvider time, IEventLog log)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
        _lockRequest = new WindowsLockRequest(time, WindowsLock.Request, log);
        _thread = new Thread(Run) { Name = "Windows session", IsBackground = true, Priority = ThreadPriority.AboveNormal };
    }

    public event Action? Locked;

    public event Action? Unlocked;

    public event Action? SecureDesktopShown;

    public event Action<string>? Failed;

    /// <summary>
    /// Starts receiving the notifications. Throws if Windows refuses them: without them, a requested
    /// lock could never be confirmed.
    /// </summary>
    public void Start()
    {
        _thread.Start();
        _ready.Wait();
        if (_startError is { } error)
        {
            throw new InvalidOperationException("The Windows session cannot be watched.", error);
        }
    }

    public void StartWatchingDesktop()
    {
        _desktopSwitched = false;
        _isWatching = true;
        _wake.Set();
    }

    public void StopWatchingDesktop() => _isWatching = false;

    public void RequestLock()
    {
        _lockRequest.Request();
        _wake.Set();
    }

    public void Dispose()
    {
        _stopping = true;
        if (_thread.IsAlive)
        {
            _wake.Set();
            if (!_thread.Join(TimeSpan.FromSeconds(1)))
            {
                return;
            }
        }

        _wake.Dispose();
        _ready.Dispose();
    }

    private void Run()
    {
        try
        {
            Open();
        }
        catch (Exception exception)
        {
            _startError = exception;
            Close();
            return;
        }
        finally
        {
            _ready.Set();
        }

        while (!_stopping)
        {
            try
            {
                Pump();
                HandleNotifications();
                CheckDesktop();
                _lockRequest.Tick();
            }
            catch (Exception exception)
            {
                // This thread must go on: it is the only one that can confirm a Windows lock.
                Failed?.Invoke($"Session watch: {exception}");
                Thread.Sleep((int)PollMilliseconds);
            }
        }

        Close();
    }

    private void Open()
    {
        s_current = this;
        var module = NativeMethods.GetModuleHandle(0);
        fixed (char* className = ClassName)
        {
            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)sizeof(NativeMethods.WindowClass),
                Procedure = &OnMessage,
                Instance = module,
                ClassName = className,
            };
            Check(NativeMethods.RegisterClassEx(in windowClass) != 0, "RegisterClassEx");
        }

        // Never shown. Not a message-only window, which does not receive every notification.
        _window = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_TOOLWINDOW, ClassName, "", 0, 0, 0, 0, 0, 0, 0, module, 0);
        Check(_window != 0, "CreateWindowEx");
        Check(NativeMethods.WTSRegisterSessionNotification(_window, 0), "WTSRegisterSessionNotification");

        _switchHook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_DESKTOPSWITCH, NativeMethods.EVENT_SYSTEM_DESKTOPSWITCH, 0, &OnDesktopSwitch, 0, 0, 0);
        if (_switchHook == 0)
        {
            _log.Write("Desktop switches are not notified: polling only.");
        }
    }

    private void Close()
    {
        if (_switchHook != 0)
        {
            _ = NativeMethods.UnhookWinEvent(_switchHook);
        }

        if (_window != 0)
        {
            _ = NativeMethods.WTSUnRegisterSessionNotification(_window);
            _ = NativeMethods.DestroyWindow(_window);
        }

        _ = NativeMethods.UnregisterClass(ClassName, NativeMethods.GetModuleHandle(0));
        s_current = null;
    }

    private void Pump()
    {
        // Polling costs battery: only while there is something to poll.
        var timeout = _isWatching || _lockRequest.IsPending ? PollMilliseconds : NativeMethods.INFINITE;
        var wake = _wake.SafeWaitHandle.DangerousGetHandle();
        Check(
            NativeMethods.MsgWaitForMultipleObjectsEx(
                1, in wake, timeout, NativeMethods.QS_ALLINPUT, NativeMethods.MWMO_INPUTAVAILABLE) != NativeMethods.WAIT_FAILED,
            "MsgWaitForMultipleObjectsEx");

        while (NativeMethods.PeekMessage(out var message, 0, 0, 0, NativeMethods.PM_REMOVE))
        {
            _ = NativeMethods.DispatchMessage(in message);
        }
    }

    private void HandleNotifications()
    {
        while (_notifications.TryDequeue(out var notification))
        {
            if (notification == NativeMethods.WTS_SESSION_LOCK)
            {
                _lockRequest.OnSessionLocked();
                Locked?.Invoke();
            }
            else if (notification == NativeMethods.WTS_SESSION_UNLOCK)
            {
                _lockRequest.OnSessionUnlocked();
                Unlocked?.Invoke();
            }
        }
    }

    private void CheckDesktop()
    {
        if (!_isWatching)
        {
            return;
        }

        // The event alone is enough: polling can miss a short switch.
        var switched = _desktopSwitched;
        var desktop = InputDesktop.Describe();
        if (switched || desktop != InputDesktop.UserDesktop)
        {
            _isWatching = false;
            SecureDesktopShown?.Invoke();
            _log.Write($"Desktop switch seen by {(switched ? "event" : "polling")}, input desktop: {desktop}.");
        }
    }

    private static void Check(bool succeeded, string call)
    {
        if (!succeeded)
        {
            var error = Marshal.GetLastPInvokeError();
            throw new Win32Exception(error, $"{call}: error {error}");
        }
    }

    [UnmanagedCallersOnly]
    private static nint OnMessage(nint window, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case NativeMethods.WM_WTSSESSION_CHANGE:
                s_current?._notifications.Enqueue((int)wParam);
                return 0;
            case NativeMethods.WM_CLOSE:
                // Another program asks to close: without this window, no lock would ever be confirmed.
                return 0;
            default:
                return NativeMethods.DefWindowProc(window, message, wParam, lParam);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnDesktopSwitch(
        nint hook, uint eventId, nint window, int objectId, int childId, uint thread, uint time)
    {
        if (s_current is { } current)
        {
            current._desktopSwitched = true;
        }
    }
}
