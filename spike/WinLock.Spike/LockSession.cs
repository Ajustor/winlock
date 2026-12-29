using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>Assemble et déroule un verrouillage. Rien n'est affiché tant que tout n'est pas prêt.</summary>
internal static class LockSession
{
    public static void Run(SpikeOptions options, SpikeLog log)
    {
        DeadMan.Arm(options.ReleaseAfterSeconds);
        log.Write($"Libération automatique armée : {options.ReleaseAfterSeconds} s. "
            + $"lock-on-switch : {options.LockOnSwitch}, self-test : {options.SelfTest}, "
            + $"process élevé : {WindowInfo.Elevation((uint)Environment.ProcessId)}");

        AppDomain.CurrentDomain.UnhandledException += (_, e) => DeadMan.Crash(log, e.ExceptionObject);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);

        // Pas de boîte de dialogue d'erreur Windows : elle retarderait la fin du process.
        const uint failCriticalErrors = 0x0001, noFaultErrorBox = 0x0002;
        _ = NativeMethods.SetErrorMode(failCriticalErrors | noFaultErrorBox);

        // L'état vaut pour ce thread, qui vit aussi longtemps que le verrou.
        const uint keepAwake = NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED | NativeMethods.ES_DISPLAY_REQUIRED;
        log.Write(NativeMethods.SetThreadExecutionState(keepAwake) != 0
            ? "Anti-veille actif."
            : $"SetThreadExecutionState a échoué, erreur {Marshal.GetLastPInvokeError()}");

        var filter = new InputFilter();
        using var session = new SessionWindow(log);
        using var overlays = new OverlaySet(log);
        using var selfTest = options.SelfTest ? new SelfTest(overlays, log) : null;
        using (var hooks = new InputHooks(filter, log))
        {
            overlays.Show();
            using var watcher = new DesktopWatcher(filter, session.RawInput, options.LockOnSwitch, log);
            session.DesktopSwitched += watcher.OnDesktopSwitched;
            session.SessionLocked += watcher.OnSessionLocked;
            session.SessionUnlocked += Application.ExitThread;

            log.Write($"Premier plan au verrouillage : {WindowInfo.Describe(NativeMethods.GetForegroundWindow())}");
            using var context = new WindowsFormsSynchronizationContext();
            if (selfTest is not null)
            {
                context.Post(_ => _ = selfTest.RunAsync(), null);
            }

            Application.Run();
        }

        _ = NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
        log.Write("Session Windows déverrouillée : sortie propre.");
    }
}
