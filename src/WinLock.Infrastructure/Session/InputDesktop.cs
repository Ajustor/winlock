using System.Runtime.InteropServices;

namespace WinLock.Infrastructure.Session;

/// <summary>Desktop that currently receives the input.</summary>
internal static unsafe class InputDesktop
{
    /// <summary>
    /// The user's desktop. Any other one is secure: sign-in, Ctrl+Alt+Del, UAC, screen saver. The
    /// reverse is false: a locked session also reports this one while its lock screen waits for a key.
    /// </summary>
    public const string UserDesktop = "Default";

    /// <summary>Never throws: a desktop that cannot be read is described, hence not the user's.</summary>
    public static string Describe()
    {
        const uint readObjects = 0x0001;
        const int nameIndex = 2;
        const int capacity = 128;

        var desktop = NativeMethods.OpenInputDesktop(0, false, readObjects);
        if (desktop == 0)
        {
            return $"inaccessible (error {Marshal.GetLastPInvokeError()})";
        }

        try
        {
            var name = stackalloc char[capacity];
            return NativeMethods.GetUserObjectInformation(desktop, nameIndex, name, capacity * sizeof(char), out _)
                ? new string(name)
                : "unknown";
        }
        finally
        {
            _ = NativeMethods.CloseDesktop(desktop);
        }
    }
}
