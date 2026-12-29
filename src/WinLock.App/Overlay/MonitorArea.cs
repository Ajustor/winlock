using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinLock.App.Overlay;

/// <param name="Bounds">Physical pixels.</param>
/// <param name="Dpi">96 at 100 % scale.</param>
/// <param name="IsPrimary">Shows the text.</param>
internal readonly record struct MonitorArea(Rectangle Bounds, uint Dpi, bool IsPrimary)
{
    public static unsafe List<MonitorArea> EnumerateAll()
    {
        var monitors = new List<MonitorArea>();
        var handle = GCHandle.Alloc(monitors);
        try
        {
            if (!NativeMethods.EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle)))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "EnumDisplayMonitors failed.");
            }
        }
        finally
        {
            handle.Free();
        }

        return monitors;
    }

    [UnmanagedCallersOnly]
    private static unsafe int OnMonitor(nint monitor, nint hdc, NativeMethods.Rect* clip, nint data)
    {
        var info = new NativeMethods.MonitorInfo { Size = (uint)sizeof(NativeMethods.MonitorInfo) };

        // On failure, the monitor was removed during the enumeration: the next one will tell.
        if (NativeMethods.GetMonitorInfo(monitor, &info))
        {
            const int effectiveDpi = 0;
            const uint primary = 1;
            var dpi = NativeMethods.GetDpiForMonitor(monitor, effectiveDpi, out var dpiX, out _) == 0 ? dpiX : 96;
            var bounds = Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom);
            ((List<MonitorArea>)GCHandle.FromIntPtr(data).Target!).Add(new MonitorArea(bounds, dpi, (info.Flags & primary) != 0));
        }

        return 1;
    }
}
