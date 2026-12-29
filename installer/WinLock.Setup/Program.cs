using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace WinLock.Setup;

/// <summary>
/// Custom actions of the Windows Installer package, which holds this program without installing it. Commands and order:
/// installer/WinLock.Msi/Package.wxs. "check-…" run as the user and may ask something; the others run elevated, without a window.
/// </summary>
internal static class Program
{
    /// <summary>UILevel of Windows Installer: 2 is /qn.</summary>
    private const int SilentLevel = 2;

    [STAThread]
    private static int Main(string[] arguments)
    {
        try
        {
            return (int)Run(arguments);
        }
        catch (RefusalException refusal)
        {
            return (int)refusal.Code;
        }
        catch (Exception exception)
        {
            // The log of Windows Installer keeps the exit code, and nothing else.
            return exception.HResult;
        }
    }

    private static ExitCode Run(string[] arguments)
    {
        switch ((arguments.FirstOrDefault(), arguments.Length))
        {
            case ("check-windows", 2):
                return Ask(arguments[1], Prerequisites.CheckWindows);
            case ("check-dotnet", 2):
                return Ask(arguments[1], Prerequisites.CheckDotNet);
            case ("check-account", 3):
                return Ask(arguments[1], () => Account.Check(arguments[2]));
            case ("check-existing", 3):
                return Ask(arguments[1], () => CheckExisting(arguments[2]));
            case ("check-running", 2):
                return Ask(arguments[1], RunningWinLock.Check);

            case ("guard-install", 2):
                Account.RequireElevation();
                Account.Validate(arguments[1]);
                RunningWinLock.Check();
                InstalledFolder.CheckZipInstallation(Layout.Folder);
                InstalledFolder.CheckProtection(Layout.ProgramFiles, Layout.Folder);
                InstalledFolder.CheckUnused(Layout.Folder);
                CreateTaskSteps().CheckName();
                return ExitCode.Success;
            case ("guard-removal", 1):
                Account.RequireElevation();
                RunningWinLock.Check();
                InstalledFolder.CheckUnused(Layout.Folder);
                return ExitCode.Success;

            case ("register-task", 2):
                Account.RequireElevation();
                Account.Validate(arguments[1]);
                InstalledFolder.CheckComplete(Layout.AppPath);
                InstalledFolder.CheckProtection(Layout.ProgramFiles, Layout.Folder);
                CreateTaskSteps().Register(arguments[1]);
                return ExitCode.Success;
            case ("remove-task", 1):
                Account.RequireElevation();
                CreateTaskSteps().Remove();
                return ExitCode.Success;
            case ("restore-task", 1):
                Account.RequireElevation();
                CreateTaskSteps().Restore();
                return ExitCode.Success;
            case ("forget-task", 1):
                Account.RequireElevation();
                CreateTaskSteps().Forget();
                return ExitCode.Success;

            case ("start", 1):
                Start();
                return ExitCode.Success;

            default:
                return ExitCode.InvalidArguments;
        }
    }

    private static TaskSteps CreateTaskSteps() => new(new TaskScheduler(), new RegistryTaskBackup(), Layout.AppPath);

    private static void CheckExisting(string upgradeCode)
    {
        InstalledFolder.CheckExisting(Layout.Folder, Package.IsInstalled(upgradeCode));
        InstalledFolder.CheckProtection(Layout.ProgramFiles, Layout.Folder);
        try
        {
            CreateTaskSteps().CheckName();
        }
        catch (UnauthorizedAccessException)
        {
            // Task of another user: the elevated check will see it.
        }
    }

    /// <summary>Runs a check, again as long as the user wants to. Nothing is shown in silent mode.</summary>
    private static ExitCode Ask(string level, Action check)
    {
        var isSilent = !int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= SilentLevel;
        while (true)
        {
            try
            {
                check();
                return ExitCode.Success;
            }
            catch (RefusalException refusal) when (!isSilent)
            {
                if (!AskToRetry(refusal))
                {
                    return refusal.Code;
                }
            }
        }
    }

    private static bool AskToRetry(RefusalException refusal)
    {
        // An elevated program would open an elevated browser.
        var canOpenPage = refusal.Link is not null && !Account.IsElevated();
        var buttons = new List<(Answer, string)>();
        if (canOpenPage)
        {
            buttons.Add((Answer.OpenPage, "Ouvrir la page"));
        }

        if (refusal.CanRetry)
        {
            buttons.Add((Answer.Retry, "Réessayer"));
        }

        buttons.Add((Answer.Cancel, refusal.CanRetry ? "Annuler" : "Fermer"));
        while (true)
        {
            switch (Dialogs.Show(refusal.Message, refusal.Details, buttons))
            {
                case Answer.OpenPage:
                    using (Process.Start(new ProcessStartInfo(refusal.Link!) { UseShellExecute = true }))
                    {
                    }

                    break;
                case Answer.Retry:
                    // The guardian ends just after the application.
                    Thread.Sleep(1000);
                    return true;
                default:
                    return false;
            }
        }
    }

    // The task gives the rights without a UAC prompt: Windows lets the user of a task start it.
    private static void Start()
    {
        try
        {
            new TaskScheduler().Start();
            for (var i = 0; i < 40; i++)
            {
                Thread.Sleep(250);
                if (RunningWinLock.IsComplete())
                {
                    return;
                }
            }
        }
        catch (Exception exception) when (exception is not RefusalException)
        {
            // Explained below, whatever the reason.
        }

        Dialogs.Show(
            "WinLock n'a pas démarré",
            "Ouvrez-le depuis le menu Démarrer. S'il ne démarre pas non plus, fermez puis rouvrez votre session Windows, " +
            "et lisez son journal :\n%LOCALAPPDATA%\\WinLock\\logs\\winlock.log",
            [(Answer.Cancel, "Fermer")]);
    }
}
