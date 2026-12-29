using System.Runtime.InteropServices;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Session;

/// <summary>The real Windows lock.</summary>
public static unsafe class WindowsLock
{
    /// <summary>
    /// Last resort before the process ends while the session is covered: returns only once Windows
    /// reports that the session is locked. Depends on no other thread of the application.
    /// </summary>
    public static void EnforceBeforeExit(IEventLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        while (!IsSessionLocked())
        {
            _ = NativeMethods.LockWorkStation();
            Thread.Sleep(WindowsLockRequest.RetryPeriod);
        }

        log.Write("The session is locked by Windows: the process may end.");
    }

    /// <returns>0, or the error code. Success does not prove that the session gets locked.</returns>
    internal static int Request() =>
        NativeMethods.LockWorkStation() ? 0 : Math.Max(1, Marshal.GetLastPInvokeError());

    /// <summary>False if Windows does not know.</summary>
    internal static bool IsSessionLocked()
    {
        const uint currentSession = 0xFFFFFFFF;
        const int sessionInfoEx = 25;
        const int lockedFlag = 0;

        if (!NativeMethods.WTSQuerySessionInformation(0, currentSession, sessionInfoEx, out var buffer, out var size))
        {
            return false;
        }

        try
        {
            // WTSINFOEX: level, padding, then session identifier, connection state and lock flag.
            const int flagIndex = 4;
            return size >= (flagIndex + 1) * sizeof(int) && ((int*)buffer)[0] == 1 && ((int*)buffer)[flagIndex] == lockedFlag;
        }
        finally
        {
            NativeMethods.WTSFreeMemory(buffer);
        }
    }
}
