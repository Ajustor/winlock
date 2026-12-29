using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

internal readonly record struct MonitorArea(nint Handle, Rectangle Bounds, Rectangle WorkArea, uint Dpi, bool IsPrimary, string Device);

internal static unsafe class Monitors
{
    public static List<MonitorArea> Enumerate()
    {
        var monitors = new List<MonitorArea>();
        var handle = GCHandle.Alloc(monitors);
        try
        {
            if (!NativeMethods.EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle)))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "EnumDisplayMonitors a échoué.");
            }
        }
        finally
        {
            handle.Free();
        }

        return monitors;
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, NativeMethods.Rect* clip, nint data)
    {
        var info = new NativeMethods.MonitorInfoEx { Size = (uint)sizeof(NativeMethods.MonitorInfoEx) };
        if (!NativeMethods.GetMonitorInfo(monitor, &info))
        {
            // Moniteur retiré pendant l'énumération : le prochain passage le constatera.
            return 1;
        }

        var dpi = NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX : 96;
        ((List<MonitorArea>)GCHandle.FromIntPtr(data).Target!).Add(new MonitorArea(
            monitor,
            ToRectangle(info.Monitor),
            ToRectangle(info.Work),
            dpi,
            (info.Flags & 1) != 0,
            new string(info.Device)));
        return 1;
    }

    private static Rectangle ToRectangle(NativeMethods.Rect rect) =>
        Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
}
