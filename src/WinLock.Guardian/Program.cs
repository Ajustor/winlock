using System.Diagnostics;
using System.Globalization;
using WinLock.Infrastructure.Guarding;
using WinLock.Infrastructure.Logging;

namespace WinLock.Guardian;

/// <summary>
/// Started by the application only, next to its executable. Shows nothing, and ends by itself. The exit
/// codes only help to read the log of the application.
/// </summary>
internal static class Program
{
    private const string AppFileName = "WinLock.App.exe";

    // The previous guardian may still be ending.
    private static readonly TimeSpan InstanceTimeout = TimeSpan.FromSeconds(3);

    private static int Main(string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var appId))
        {
            return 2;
        }

        using var log = new FileLog(FileLog.DefaultDirectory, name: "guardian");
        try
        {
            using var instance = new Mutex(initiallyOwned: false, @"Local\WinLock.Guardian");
            if (!TryTake(instance))
            {
                log.Write("Another guardian is still running.");
                return 1;
            }

            // It must still be heard on a busy machine. It sleeps nearly all the time.
            using var self = Process.GetCurrentProcess();
            self.PriorityClass = ProcessPriorityClass.High;

            var folder = Path.GetDirectoryName(Environment.ProcessPath)!;
            GuardianHost.Watch(args[0], appId, Path.Combine(folder, AppFileName), log);
            return 0;
        }
        catch (Exception exception)
        {
            // Never armed: the application is told by the end of this process.
            log.Write($"Start failed: {exception}");
            return 4;
        }
    }

    private static bool TryTake(Mutex instance)
    {
        try
        {
            return instance.WaitOne(InstanceTimeout);
        }
        catch (AbandonedMutexException)
        {
            // The previous guardian was killed: the mutex is taken all the same.
            return true;
        }
    }
}
