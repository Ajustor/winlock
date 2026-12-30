using System.Runtime.InteropServices;

namespace WinLock.App.Appearance;

/// <summary>
/// Dialog box that asks for a picture, on a thread of its own: it runs code of the Windows shell, which can
/// stop for a long time on a network drive. The thread of the interface must stay able to cover the screen.
/// </summary>
internal sealed class PictureQuestion
{
    private volatile uint _threadId;

    /// <summary>Returns the path, or null if the user gave up. Nothing keeps it.</summary>
    public Task<string?> AskAsync()
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            _threadId = NativeMethods.GetCurrentThreadId();
            try
            {
                // The path would otherwise go to the recent files of Windows.
                using var dialog = new OpenFileDialog
                {
                    AddToRecent = false, Filter = AppearanceText.PictureFilter, Title = AppearanceText.ChoosePicture,
                };
                answer.SetResult(dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null);
            }
            catch (Exception exception)
            {
                answer.SetException(exception);
            }
            finally
            {
                _threadId = 0;
            }
        })
        {
            IsBackground = true, Name = "Picture question",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return answer.Task;
    }

    /// <summary>As if the user gave up. Does nothing if nothing is asked.</summary>
    public void Cancel()
    {
        var threadId = _threadId;
        if (threadId != 0)
        {
            Close(threadId, owner: 0);
        }
    }

    /// <summary>Asks the dialog boxes of a thread to close, whatever Windows made them of.</summary>
    /// <param name="threadId">Thread that displays them.</param>
    /// <param name="owner">Only those opened by this window, even through another one. Zero: all.</param>
    public static unsafe void Close(uint threadId, nint owner)
    {
        var search = new Search(owner, []);
        var handle = GCHandle.Alloc(search);
        try
        {
            _ = NativeMethods.EnumThreadWindows(threadId, &OnWindow, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        // Later, from the loop of the dialog box itself.
        search.Found.ForEach(window => NativeMethods.PostMessage(window, NativeMethods.WM_CLOSE, 0, 0));
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint window, nint data)
    {
        // A dialog box disables its owner: only the last one, if they are nested, can answer.
        var search = (Search)GCHandle.FromIntPtr(data).Target!;
        if (NativeMethods.IsWindowVisible(window) && NativeMethods.IsWindowEnabled(window))
        {
            var ancestor = window;
            do
            {
                ancestor = NativeMethods.GetWindow(ancestor, NativeMethods.GW_OWNER);
            }
            while (ancestor != 0 && ancestor != search.Owner);

            if (ancestor == search.Owner)
            {
                search.Found.Add(window);
            }
        }

        return 1;
    }

    private sealed record Search(nint Owner, List<nint> Found);
}
