using System.Diagnostics.CodeAnalysis;

namespace WinLock.App.Startup;

internal static class ExitCode
{
    public const int Success = 0;
    public const int AlreadyRunning = 1;
    public const int InvalidArguments = 2;
    public const int DevRelease = 3;
    public const int Failure = 4;

    /// <summary>
    /// Ends the process at once, from any thread. Windows removes the black screen and the hooks: only
    /// once the session is unlocked, or protected by Windows.
    /// </summary>
    [DoesNotReturn]
    public static void Kill(int exitCode)
    {
        _ = NativeMethods.TerminateProcess(NativeMethods.GetCurrentProcess(), (uint)exitCode);
        Environment.FailFast("TerminateProcess failed.");
    }
}
