using System.Diagnostics;

namespace WinLock.App.Startup;

/// <summary>
/// Development only. After each lock, ends the process whatever happens: Windows then removes the
/// hooks and the windows. The threads take no lock, write nothing and cannot be cancelled, so that
/// they depend on nothing: the process ends even if the PC was unlocked in the meantime.
/// </summary>
/// <param name="seconds">Delay, bounded here again.</param>
/// <param name="terminate">Ends the process at once.</param>
internal sealed class DevRelease(int seconds, Action terminate)
{
    private long _deadline;

    /// <summary>Time left before the end of the process, or null if nothing is armed.</summary>
    public int? RemainingSeconds => Interlocked.Read(ref _deadline) is not 0 and var deadline
        ? (int)Math.Ceiling(Math.Max(0, Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalSeconds))
        : null;

    /// <summary>Returns once the thread is really running.</summary>
    public void Arm()
    {
        var delay = TimeSpan.FromSeconds(Math.Clamp(seconds, 1, AppOptions.MaxReleaseSeconds));
        var deadline = Stopwatch.GetTimestamp() + (long)(delay.TotalSeconds * Stopwatch.Frequency);

        // Not disposed: the thread may still be inside Set when Wait returns.
        var running = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            running.Set();
            Thread.Sleep(delay);
            terminate();
        })
        {
            Name = "Development release",
            IsBackground = true,
            Priority = ThreadPriority.Highest,
        };
        thread.Start();
        running.Wait();

        // The first lock decides: its thread ends the process.
        Interlocked.CompareExchange(ref _deadline, deadline, 0);
    }
}
