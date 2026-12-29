using System;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WinLock.Setup;

internal static class NativeMethods
{
    public const int WtsUserName = 5;
    public const int WtsDomainName = 7;

    [StructLayout(LayoutKind.Sequential)]
    public struct SessionInfo
    {
        public int SessionId;
        public IntPtr StationName;
        public int State;
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSEnumerateSessionsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr sessions, out int count);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WTSQuerySessionInformation(IntPtr server, int session, int information, out IntPtr buffer, out int size);

    [DllImport("wtsapi32.dll")]
    public static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("msi.dll", EntryPoint = "MsiEnumRelatedProductsW", CharSet = CharSet.Unicode)]
    public static extern int MsiEnumRelatedProducts(string upgradeCode, int reserved, int index, [Out] char[] productCode);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    public delegate int TaskDialogCallback(IntPtr window, uint notification, IntPtr w, IntPtr l, IntPtr data);

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    public struct TaskDialogConfig
    {
        public int Size;
        public IntPtr Parent;
        public IntPtr Instance;
        public uint Flags;
        public uint CommonButtons;
        public string WindowTitle;
        public IntPtr MainIcon;
        public string MainInstruction;
        public string Content;
        public int ButtonCount;
        public IntPtr Buttons;
        public int DefaultButton;
        public int RadioButtonCount;
        public IntPtr RadioButtons;
        public int DefaultRadioButton;
        public string? VerificationText;
        public string? ExpandedInformation;
        public string? ExpandedControlText;
        public string? CollapsedControlText;
        public IntPtr FooterIcon;
        public string? Footer;
        public TaskDialogCallback Callback;
        public IntPtr CallbackData;
        public int Width;
    }

    [DllImport("comctl32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern void TaskDialogIndirect(in TaskDialogConfig config, out int button, IntPtr radioButton, IntPtr verification);
}
