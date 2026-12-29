using System.Diagnostics;

namespace WinLock.Spike;

/// <summary>Décrit une fenêtre pour le journal, sans son titre : il peut contenir des données privées.</summary>
internal static unsafe class WindowInfo
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevation = 20;

    public static string ClassName(nint window)
    {
        var buffer = stackalloc char[256];
        var length = NativeMethods.GetClassName(window, buffer, 256);
        return length > 0 ? new string(buffer, 0, length) : "?";
    }

    public static string Describe(nint window)
    {
        if (window == 0)
        {
            return "aucune";
        }

        _ = NativeMethods.GetWindowThreadProcessId(window, out var processId);
        return $"classe {ClassName(window)}, process {ProcessName(processId)}, élevé : {Elevation(processId)}, bande {Band(window)}";
    }

    /// <summary>« refusé » signifie en pratique un process plus privilégié que le nôtre.</summary>
    public static string Elevation(uint processId)
    {
        var process = NativeMethods.OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process == 0)
        {
            return "refusé";
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(process, TokenQuery, out var token))
            {
                return "refusé";
            }

            try
            {
                return NativeMethods.GetTokenInformation(token, TokenElevation, out var elevated, sizeof(uint), out _)
                    ? elevated != 0 ? "oui" : "non"
                    : "inconnu";
            }
            finally
            {
                _ = NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(process);
        }
    }

    /// <summary>Fenêtres visibles, non masquées par DWM, placées au-dessus de <paramref name="overlay"/>.</summary>
    public static List<nint> VisibleAbove(nint overlay, IReadOnlyCollection<nint> ignored)
    {
        var above = new List<nint>();
        var current = overlay;
        for (var i = 0; i < 500; i++)
        {
            current = NativeMethods.GetWindow(current, NativeMethods.GW_HWNDPREV);
            if (current == 0)
            {
                break;
            }

            if (!ignored.Contains(current) && IsReallyVisible(current))
            {
                above.Add(current);
            }
        }

        return above;
    }

    private static bool IsReallyVisible(nint window)
    {
        if (!NativeMethods.IsWindowVisible(window)
            || !NativeMethods.GetWindowRect(window, out var rect)
            || rect.Right - rect.Left <= 1
            || rect.Bottom - rect.Top <= 1)
        {
            return false;
        }

        return NativeMethods.DwmGetWindowAttribute(window, NativeMethods.DWMWA_CLOAKED, out var cloaked, sizeof(uint)) != 0
            || cloaked == 0;
    }

    private static string ProcessName(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return "?";
        }
    }

    private static string Band(nint window)
    {
        try
        {
            return NativeMethods.GetWindowBand(window, out var band) ? $"{band}" : "?";
        }
        catch (EntryPointNotFoundException)
        {
            return "?";
        }
    }
}
