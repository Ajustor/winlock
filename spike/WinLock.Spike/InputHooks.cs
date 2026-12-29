using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>Hooks bas niveau sur un thread dédié à leur boucle de messages.</summary>
internal sealed unsafe class InputHooks : IDisposable
{
    private static InputFilter? s_filter;

    private readonly SpikeLog _log;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private int _installError;

    public InputHooks(InputFilter filter, SpikeLog log)
    {
        s_filter = filter;
        _log = log;
        _thread = new Thread(Run) { Name = "Hooks", IsBackground = true, Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait();
        if (_installError != 0)
        {
            throw new Win32Exception(_installError, "Installation des hooks impossible.");
        }
    }

    public void Dispose()
    {
        if (!NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, 0, 0))
        {
            _log.Write($"PostThreadMessage(WM_QUIT) : erreur {Marshal.GetLastPInvokeError()}");
        }

        if (!_thread.Join(1000))
        {
            _log.Write("Le thread des hooks ne s'arrête pas ; la fin du process les retirera.");
        }
    }

    private void Run()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        CompileCallbacks();
        var module = NativeMethods.GetModuleHandle(0);
        var keyboard = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, &OnKeyboard, module, 0);
        _installError = ErrorIfNull(keyboard);
        nint mouse = 0;
        if (keyboard != 0)
        {
            mouse = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, &OnMouse, module, 0);
            _installError = ErrorIfNull(mouse);
        }

        if (_installError == 0)
        {
            // Entre l'installation et GetMessage, les événements attendent ce thread :
            // aucun appui ni relâchement ne peut se glisser entre ce relevé et le premier callback.
            MarkHeldKeys(s_filter!);
        }

        _ready.Set();

        if (_installError == 0)
        {
            _log.Write("Hooks clavier et souris installés.");
            int result;
            while ((result = NativeMethods.GetMessage(out _, 0, 0, 0)) > 0)
            {
            }

            if (result < 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetMessage a échoué sur le thread des hooks.");
            }
        }

        Unhook(keyboard, "clavier");
        Unhook(mouse, "souris");
    }

    private static int ErrorIfNull(nint hook) => hook == 0 ? Math.Max(1, Marshal.GetLastPInvokeError()) : 0;

    private void Unhook(nint hook, string name)
    {
        if (hook != 0 && !NativeMethods.UnhookWindowsHookEx(hook))
        {
            _log.Write($"Retrait du hook {name} : erreur {Marshal.GetLastPInvokeError()}");
        }
    }

    /// <summary>
    /// Compile d'avance le chemin des callbacks. Machine chargée, une compilation au premier événement pourrait
    /// dépasser le délai accordé aux hooks, et Windows les retirerait sans prévenir.
    /// </summary>
    private static void CompileCallbacks()
    {
        const BindingFlags declared =
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo[] methods =
        [
            .. typeof(InputFilter).GetMethods(declared),
            typeof(InputHooks).GetMethod(nameof(OnKeyboard), declared)!,
            typeof(InputHooks).GetMethod(nameof(OnMouse), declared)!,
            typeof(NativeMethods).GetMethod(nameof(NativeMethods.CallNextHookEx), declared)!,
        ];
        Array.ForEach(methods, method => RuntimeHelpers.PrepareMethod(method.MethodHandle));
    }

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
                // Boutons inversés : GetAsyncKeyState parle du bouton physique, le hook peut-être de l'autre.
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
            var isUp = (data->Flags & 0x80) != 0;
            if (s_filter!.OnKeyboard(data->VirtualKey, isUp, data->Flags, data->ExtraInfo))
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
