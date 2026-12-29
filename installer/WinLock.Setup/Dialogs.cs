using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace WinLock.Setup;

internal enum Answer
{
    Cancel = 2, // Also the Escape key and the closing cross.
    Retry = 100,
    OpenPage = 101,
}

/// <summary>Task dialogs: the standard message boxes have buttons in the language of Windows.</summary>
internal static class Dialogs
{
    private const uint AllowCancellation = 0x8;
    private const uint SizeToContent = 0x01000000;
    private const uint DialogCreated = 0;
    private const uint NoSizeNoMove = 0x3;
    private static readonly IntPtr WarningIcon = new(0xFFFF);
    private static readonly IntPtr TopMost = new(-1);

    public static Answer Show(string title, string details, IReadOnlyList<(Answer Answer, string Text)> buttons)
    {
        var entrySize = sizeof(int) + IntPtr.Size;
        var texts = buttons.Select(button => Marshal.StringToHGlobalUni(button.Text)).ToList();
        var memory = Marshal.AllocHGlobal(entrySize * buttons.Count);
        try
        {
            // TASKDIALOG_BUTTON, packed.
            for (var index = 0; index < buttons.Count; index++)
            {
                Marshal.WriteInt32(memory, index * entrySize, (int)buttons[index].Answer);
                Marshal.WriteIntPtr(memory, (index * entrySize) + sizeof(int), texts[index]);
            }

            var config = new NativeMethods.TaskDialogConfig
            {
                Size = Marshal.SizeOf<NativeMethods.TaskDialogConfig>(),
                Flags = AllowCancellation | SizeToContent,
                WindowTitle = "WinLock",
                MainIcon = WarningIcon,
                MainInstruction = title,
                Content = KeepWithQuotes(details),
                ButtonCount = buttons.Count,
                Buttons = memory,
                DefaultButton = (int)buttons[0].Answer,
                Callback = BringToFront,
            };
            NativeMethods.TaskDialogIndirect(in config, out var button, IntPtr.Zero, IntPtr.Zero);
            GC.KeepAlive(config.Callback);
            return (Answer)button;
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
            texts.ForEach(Marshal.FreeHGlobal);
        }
    }

    // No line break between a quotation mark and its word.
    private static string KeepWithQuotes(string text) => text.Replace("« ", "«\u00A0").Replace(" »", "\u00A0»");

    // The window of Windows Installer belongs to another process and would stay above.
    private static int BringToFront(IntPtr window, uint notification, IntPtr w, IntPtr l, IntPtr data)
    {
        if (notification == DialogCreated)
        {
            NativeMethods.SetWindowPos(window, TopMost, 0, 0, 0, 0, NoSizeNoMove);
            NativeMethods.SetForegroundWindow(window);
        }

        return 0;
    }
}
