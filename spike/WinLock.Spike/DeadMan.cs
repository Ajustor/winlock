using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace WinLock.Spike;

/// <summary>
/// Libération automatique. Un thread dédié tue le process : Windows retire alors hooks et fenêtres.
/// Ce thread ne prend aucun verrou et n'écrit nulle part, pour ne dépendre de personne.
/// </summary>
internal static class DeadMan
{
    public const uint ExitAutoRelease = 3;
    public const uint ExitFailure = 4;

    private const int NoticeMilliseconds = 300;

    private static long s_deadline;
    private static volatile bool s_imminent;

    /// <summary>Vrai juste avant la fin, pour que le thread de surveillance écrive un dernier bilan.</summary>
    public static bool Imminent => s_imminent;

    public static int RemainingSeconds =>
        (int)Math.Ceiling(Math.Max(0, Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), s_deadline).TotalSeconds));

    /// <summary>Ne rend la main qu'une fois le thread réellement en route.</summary>
    public static void Arm(int seconds)
    {
        // Borne propre à ce thread : une erreur dans la lecture des options ne doit pas allonger le verrou.
        var delay = Math.Clamp(seconds, 1, SpikeOptions.MaxReleaseSeconds) * 1000;
        s_deadline = Stopwatch.GetTimestamp() + (delay * Stopwatch.Frequency / 1000);

        var running = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            running.Set();
            Thread.Sleep(delay - NoticeMilliseconds);
            s_imminent = true;
            Thread.Sleep(NoticeMilliseconds);
            Kill(ExitAutoRelease);
        })
        {
            Name = "DeadMan",
            IsBackground = true,
            Priority = ThreadPriority.Highest,
        };
        thread.Start();
        running.Wait();
    }

    [DoesNotReturn]
    public static void Kill(uint exitCode)
    {
        _ = NativeMethods.TerminateProcess(NativeMethods.GetCurrentProcess(), exitCode);
        Environment.FailFast("TerminateProcess a échoué.");
    }

    [DoesNotReturn]
    public static void Crash(SpikeLog? log, object exception)
    {
        log?.TryWrite($"ERREUR FATALE, arrêt du process : {exception}");
        Kill(ExitFailure);
    }
}
