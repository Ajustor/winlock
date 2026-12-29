using WinLock.Application.Locking;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Session;

namespace WinLock.App.Startup;

/// <summary>Unexpected errors: none may uncover the session before Windows protects it.</summary>
internal sealed class CrashGuard(LockController controller, IEventLog log)
{
    private bool _isShowingError;

    public void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // The process ends when this handler returns, wherever the exception comes from.
            log.Write($"Fatal error: {e.ExceptionObject}");
            if (controller.State != LockState.Unlocked)
            {
                WindowsLock.EnforceBeforeExit(log);
            }

            ExitCode.Kill(ExitCode.Failure);
        };

        // The user interface survives its errors: its windows cover the screen.
        System.Windows.Forms.Application.ThreadException += (_, e) => OnInterfaceError(e.Exception);

        controller.ReleaseFailed += () =>
        {
            log.Write("Unlocked, but the black screen or the hooks remain: ending the process.");
            ExitCode.Kill(ExitCode.Failure);
        };
    }

    private void OnInterfaceError(Exception exception)
    {
        controller.ReportAnomaly($"User interface: {exception}");
        if (controller.State != LockState.Unlocked || _isShowingError)
        {
            return;
        }

        _isShowingError = true;
        try
        {
            Dialogs.ShowUnexpectedError();
        }
        finally
        {
            _isShowingError = false;
        }
    }
}
