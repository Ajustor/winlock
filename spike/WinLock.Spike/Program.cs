namespace WinLock.Spike;

/// <summary>
/// Prototype jetable de la validation technique (docs/SPIKE.md).
/// Codes de sortie : 0 fin normale, 2 arguments refusés, 3 libération automatique, 4 erreur.
/// </summary>
internal static class Program
{
    private const int ExitUsage = 2;

    [STAThread]
    private static int Main(string[] args)
    {
        var options = SpikeOptions.Parse(args, out var error);
        if (options is null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(SpikeOptions.Usage);
            return ExitUsage;
        }

        var dpiAware = Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var log = new SpikeLog();
        try
        {
            log.Print($"Journal : {log.FilePath}");
            if (!dpiAware)
            {
                log.Print("ATTENTION : mode DPI par moniteur v2 refusé, dimensions peu fiables.");
            }

            if (options.Probe)
            {
                MachineProbe.Run(log);
            }
            else
            {
                LockSession.Run(options, log);
            }

            return 0;
        }
        catch (Exception e)
        {
            // Un terminal en cours de sélection bloque les écritures : ne pas retarder l'arrêt pour un message.
            _ = Task.Run(() => Console.Error.WriteLine($"Erreur : {e.Message}")).Wait(500);
            DeadMan.Crash(log, e);
            return (int)DeadMan.ExitFailure;
        }
    }
}
