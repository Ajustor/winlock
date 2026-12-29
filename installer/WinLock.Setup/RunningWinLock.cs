using System;
using System.Diagnostics;
using System.Linq;

namespace WinLock.Setup;

/// <summary>
/// WinLock offers « Quitter » only while the session is unlocked. Nothing here stops it: under the black screen, that would
/// open the session of the user.
/// </summary>
internal static class RunningWinLock
{
    private static readonly string[] Names = ["WinLock.App", "WinLock.Guardian"];

    /// <summary>Processes of every session.</summary>
    public static void Check() => Check(name => Process.GetProcessesByName(name).Length);

    public static bool IsComplete() => Names.All(name => Process.GetProcessesByName(name).Length > 0);

    public static void Check(Func<string, int> countProcesses)
    {
        if (Names.Any(name => countProcesses(name) > 0))
        {
            throw new RefusalException(
                ExitCode.StillRunning,
                "Quittez d'abord WinLock",
                "1. Dans la zone de notification, parfois derrière la flèche « ^ », clic droit sur le cadenas de WinLock.\n" +
                "2. Choisissez « Quitter ».\n\n" +
                "Si WinLock tourne aussi dans la session d'un autre utilisateur, quittez-le dans cette session.\n\n" +
                "Choisissez ensuite « Réessayer ». Rien n'est modifié tant que WinLock tourne.");
        }
    }
}
