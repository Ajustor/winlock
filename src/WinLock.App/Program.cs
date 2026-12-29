using WinLock.App.Overlay;
using WinLock.App.Startup;
using WinLock.App.Tray;
using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Input;
using WinLock.Infrastructure.Logging;
using WinLock.Infrastructure.Power;
using WinLock.Infrastructure.Session;
using WinLock.Infrastructure.Storage;

namespace WinLock.App;

/// <summary>Composition root.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (!AppOptions.TryParse(args, AppOptions.IsDebugBuild, out var options, out var error))
        {
            Dialogs.ShowInvalidArguments(error);
            return ExitCode.InvalidArguments;
        }

        using var instance = new Mutex(initiallyOwned: false, @"Local\WinLock.App", out var isFirstInstance);
        if (!isFirstInstance)
        {
            Dialogs.ShowAlreadyRunning();
            return ExitCode.AlreadyRunning;
        }

        using var log = new FileLog(FileLog.DefaultDirectory);
        log.Write($"Started. Automatic release: {(options.ReleaseAfterSeconds is { } delay ? $"{delay} s" : "none")}.");

        var store = new JsonPairingStore(JsonPairingStore.DefaultPath);
        return TryLoadConfiguration(store, log) ? Run(options, store, log) : ExitCode.Failure;
    }

    private static int Run(AppOptions options, JsonPairingStore store, FileLog log)
    {
        // If the interface stops responding, Windows must not replace the black windows.
        NativeMethods.DisableProcessWindowsGhosting();
        System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        using var context = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);

        var devRelease = options.ReleaseAfterSeconds is { } seconds
            ? new DevRelease(seconds, () => ExitCode.Kill(ExitCode.DevRelease))
            : null;
        using var screen = new LockScreen(new UiThread(context), () => devRelease?.RemainingSeconds);
        using var input = new InputBlocker(log);
        using var session = new WindowsSession(TimeProvider.System, log);
        using var controller = new LockController(
            screen,
            input,
            session,
            new PowerManager(),
            new PairingWindow(TimeProvider.System),
            log,
            beforeLock: devRelease is null ? null : devRelease.Arm);
        new CrashGuard(controller, log).Install();

        try
        {
            session.Start();
        }
        catch (InvalidOperationException exception)
        {
            log.Write($"Start failed: {exception}");
            Dialogs.ShowStartFailure();
            return ExitCode.Failure;
        }

        using var tray = new TrayApplication(controller, store, log);

        // From inside the loop: the user can already lock or quit while the message is displayed.
        context.Post(_ => tray.RegisterShortcut(), null);
        System.Windows.Forms.Application.Run(tray);

        // The loop also ends if another program posts WM_QUIT to this thread.
        if (!controller.StopAsync().GetAwaiter().GetResult())
        {
            WindowsLock.EnforceBeforeExit(log);
        }

        log.Write("Stopped.");
        return ExitCode.Success;
    }

    /// <summary>Returns false if the user prefers to quit, or if there is no way to go on.</summary>
    private static bool TryLoadConfiguration(JsonPairingStore store, FileLog log)
    {
        try
        {
            _ = store.Load();
            return true;
        }
        catch (PairingStoreException exception)
        {
            log.Write(exception.Message);
        }

        if (!Dialogs.ConfirmStartOver(JsonPairingStore.DefaultPath))
        {
            return false;
        }

        try
        {
            _ = store.StartOver(DateTimeOffset.Now);
            log.Write("Configuration set aside at the user's request.");
            return true;
        }
        catch (PairingStoreException exception)
        {
            log.Write(exception.Message);
            Dialogs.ShowStartOverFailure(JsonPairingStore.DefaultPath);
            return false;
        }
    }
}
