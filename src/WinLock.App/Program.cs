using WinLock.App.Appearance;
using WinLock.App.Overlay;
using WinLock.App.Pairing;
using WinLock.App.Startup;
using WinLock.App.Tray;
using WinLock.Application.Connections;
using WinLock.Application.Guarding;
using WinLock.Application.Locking;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Application.Unlocking;
using WinLock.Domain;
using WinLock.Infrastructure.Bluetooth;
using WinLock.Infrastructure.Cryptography;
using WinLock.Infrastructure.Guarding;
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

        using var guardian = new GuardianLink(log);

        // Only debug builds accept the option. The guardian knows nothing of it: it is disarmed like after
        // an unlock, over a channel that no other program can use.
        var devRelease = options.ReleaseAfterSeconds is { } seconds
            ? new DevRelease(seconds, () => DevRelease.Terminate(
                guardian.Disarm, () => ExitCode.Kill(ExitCode.DevRelease), TimeSpan.FromMilliseconds(500)))
            : null;
        var ui = new UiThread(context);
        using var backdrops = new Backdrops(ui, MonitorArea.EnumerateAll, hasCountdown: devRelease is not null, log);
        using var screen = new LockScreen(ui, backdrops, () => devRelease?.RemainingSeconds);
        using var input = new InputBlocker(log);
        using var session = new WindowsSession(TimeProvider.System, log);
        var pairingWindow = new PairingWindow(TimeProvider.System);
        using var controller = new LockController(
            screen,
            input,
            session,
            new PowerManager(),
            guardian,
            pairingWindow,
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

        guardian.Unavailable += () => ui.Post(() =>
        {
            if (controller.State == LockState.Unlocked)
            {
                Dialogs.ShowGuardianUnavailable();
            }
        });
        guardian.Start(
        [
            new Responder("lock queue", controller.Ping),
            new Responder("user interface", ui.Post),
            new Responder("input hooks", input.Ping),
        ]);

        using var transport = new RfcommTransport(log);
        using var pairing = new PairingDialog(ui, controller, pairingWindow, store, transport);
        using var watcher = new PhoneWatcher(
            controller, store, new BluetoothPresence(log), transport, TimeProvider.System, log);
        transport.Start(CreateServer(controller, watcher, pairingWindow, pairing, store, log).ServeAsync);
        watcher.Start();

        var lockScreenStore = new JsonLockScreenStore(JsonLockScreenStore.DefaultPath, log);
        LoadLockScreen(lockScreenStore, backdrops, ui);
        using var appearance = new AppearanceDialog(controller, lockScreenStore, backdrops);
        using var tray = new TrayApplication(controller, store, pairing, watcher, appearance, log);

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

    /// <summary>In the background: a lock requested before the end is simply black.</summary>
    private static void LoadLockScreen(JsonLockScreenStore store, Backdrops backdrops, UiThread ui) => Task.Run(() =>
    {
        var lockScreen = store.Load();
        ui.Post(() => backdrops.Use(lockScreen));
    });

    private static ServePhoneUseCase CreateServer(
        LockController controller,
        PhoneWatcher watcher,
        PairingWindow window,
        IPairingPrompt prompt,
        IPairingStore store,
        IEventLog log)
    {
        // Shared: an attacker must not get more attempts by alternating the requests.
        var limiter = new FailureLimiter(TimeProvider.System);
        var verifier = new EcdsaSignatureVerifier();
        return new ServePhoneUseCase(
            store,
            new UnlockUseCase(store, verifier, limiter),
            new PhoneLockUseCase(store, verifier),
            new PairPhoneUseCase(store, verifier, limiter, window),
            controller,
            watcher,
            prompt,
            Environment.MachineName,
            TimeProvider.System,
            log);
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
