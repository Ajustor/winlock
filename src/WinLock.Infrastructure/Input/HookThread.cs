using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Input;

/// <summary>
/// Thread that owns both hooks and does nothing else: Windows silently removes a hook whose thread
/// is slow to answer.
/// </summary>
internal sealed unsafe class HookThread
{
    private const uint PingMessage = NativeMethods.WM_APP;

    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    // The callbacks are static. One lock at a time, so one filter at a time.
    private static volatile InputFilter? s_filter;

    private readonly IEventLog _log;
    private readonly Action<string> _failed;
    private readonly Thread _thread;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _stopping;
    private uint _threadId;
    private volatile bool _isStopped;
    private Action? _pingAnswer;

    public HookThread(InputFilter filter, IEventLog log, Action<string> failed)
    {
        Filter = filter;
        _log = log;
        _failed = failed;
        _thread = new Thread(Run) { Name = "Input hooks", IsBackground = true, Priority = ThreadPriority.Highest };
    }

    public InputFilter Filter { get; }

    /// <summary>
    /// Returns once both hooks are installed, or throws. In both cases, call <see cref="Stop"/> afterwards.
    /// </summary>
    public void Start()
    {
        s_filter = Filter;
        _thread.Start();
        if (!_started.Task.Wait(StartTimeout))
        {
            throw new TimeoutException("The hook thread did not start in time.");
        }
    }

    /// <summary>Returns once the hooks are removed, which Windows guarantees when their thread ends.</summary>
    public void Stop()
    {
        _stopping = true;
        if (Volatile.Read(ref _threadId) is not 0 and var threadId)
        {
            // Fails if the thread has already ended.
            _ = NativeMethods.PostThreadMessage(threadId, NativeMethods.WM_QUIT, 0, 0);
        }

        if (!_thread.Join(StopTimeout))
        {
            throw new TimeoutException("The hook thread did not stop in time.");
        }

        // Nothing left to check. Without this, a request made during the stop would never be answered.
        _isStopped = true;
        AnswerPing();
    }

    /// <summary>
    /// Runs the action on this thread, between two events, to prove that it is not stuck; at once if it
    /// has been stopped. One request at a time.
    /// </summary>
    public void Ping(Action answered)
    {
        Interlocked.Exchange(ref _pingAnswer, answered);
        if (_isStopped)
        {
            AnswerPing();
        }
        else
        {
            // Fails if the thread is not ready, and answers later, or if it has died, and never answers.
            _ = NativeMethods.PostThreadMessage(Volatile.Read(ref _threadId), PingMessage, 0, 0);
        }
    }

    private void AnswerPing() => Interlocked.Exchange(ref _pingAnswer, null)?.Invoke();

    private void Run()
    {
        nint keyboard = 0, mouse = 0;
        try
        {
            // Creates the message queue, so that Stop can always post to it.
            _ = NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.PM_NOREMOVE);
            Volatile.Write(ref _threadId, NativeMethods.GetCurrentThreadId());
            CompileCallbacks();

            keyboard = Install(NativeMethods.WH_KEYBOARD_LL, &OnKeyboard);
            mouse = Install(NativeMethods.WH_MOUSE_LL, &OnMouse);

            // Events wait for this thread between the installation and GetMessage: no press or release
            // can slip in between this reading and the first callback.
            MarkHeldKeys(Filter);
            _started.SetResult();
        }
        catch (Exception exception)
        {
            // A single hook still protects until Windows is locked: keep it, and keep pumping for it.
            _started.SetException(exception);
        }

        try
        {
            // A request made before this thread could receive it.
            AnswerPing();
            Pump();
        }
        catch (Exception exception)
        {
            _failed($"The hook thread stopped: {exception}");
        }
        finally
        {
            Uninstall(keyboard);
            Uninstall(mouse);
        }
    }

    private static nint Install(int id, delegate* unmanaged<int, nuint, nint, nint> callback)
    {
        var hook = NativeMethods.SetWindowsHookEx(id, callback, NativeMethods.GetModuleHandle(0), 0);
        return hook != 0 ? hook : throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private void Uninstall(nint hook)
    {
        if (hook != 0 && !NativeMethods.UnhookWindowsHookEx(hook))
        {
            _log.Write($"A hook could not be removed (error {Marshal.GetLastPInvokeError()}): Windows may have dropped it.");
        }
    }

    private void Pump()
    {
        while (!_stopping)
        {
            if (NativeMethods.GetMessage(out var message, 0, 0, 0) < 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            if (message.Id == PingMessage)
            {
                AnswerPing();
            }
        }
    }

    /// <summary>
    /// Compiles the callbacks ahead of time. On a busy machine, compiling them on the first event could
    /// exceed the delay given to hooks.
    /// </summary>
    private static void CompileCallbacks()
    {
        const BindingFlags declared =
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo[] methods =
        [
            .. typeof(InputFilter).GetMethods(declared),
            typeof(HookThread).GetMethod(nameof(OnKeyboard), declared)!,
            typeof(HookThread).GetMethod(nameof(OnMouse), declared)!,
            typeof(NativeMethods).GetMethod(nameof(NativeMethods.CallNextHookEx), declared)!,
        ];
        Array.ForEach(methods, method => RuntimeHelpers.PrepareMethod(method.MethodHandle));
    }

    /// <summary>Includes the keys of the shortcut that has just triggered the lock.</summary>
    private static void MarkHeldKeys(InputFilter filter)
    {
        for (var key = 1; key < 255; key++)
        {
            if (NativeMethods.GetAsyncKeyState(key) >= 0)
            {
                continue;
            }

            filter.MarkHeld(key);
            if (key is 1 or 2 && NativeMethods.GetSystemMetrics(NativeMethods.SM_SWAPBUTTON) != 0)
            {
                // Swapped buttons: this call reports the physical one, the hook may report the other.
                filter.MarkHeld(3 - key);
            }
        }
    }

    [UnmanagedCallersOnly]
    private static nint OnKeyboard(int code, nuint wParam, nint lParam)
    {
        if (code >= 0)
        {
            var data = (NativeMethods.KeyboardHookData*)lParam;
            if (s_filter!.OnKeyboard(data->VirtualKey, data->Flags, data->ExtraInfo))
            {
                return 1;
            }
        }

        return NativeMethods.CallNextHookEx(0, code, wParam, lParam);
    }

    [UnmanagedCallersOnly]
    private static nint OnMouse(int code, nuint wParam, nint lParam)
    {
        if (code >= 0)
        {
            var data = (NativeMethods.MouseHookData*)lParam;
            if (s_filter!.OnMouse((uint)wParam, data->MouseData, data->Flags, data->ExtraInfo))
            {
                return 1;
            }
        }

        return NativeMethods.CallNextHookEx(0, code, wParam, lParam);
    }
}
