using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinLock.Infrastructure.Storage;

/// <summary>
/// A folder that any program of the user can change, used with administrator rights. No link is followed,
/// neither in place of the folder nor in place of a file: it could lead the reading or the writing
/// elsewhere. While this object exists, the folder cannot be renamed nor replaced.
/// </summary>
internal sealed class LinkFreeFolder : IDisposable
{
    private readonly SafeFileHandle _handle;
    private readonly string _path;

    private LinkFreeFolder(string path, SafeFileHandle handle)
    {
        _path = path;
        _handle = handle;
    }

    /// <exception cref="IOException">Missing, unusable, or a link.</exception>
    public static LinkFreeFolder Open(string path)
    {
        // Listing is needed: Windows ignores the sharing of a handle that only reads attributes.
        const uint listAndReadAttributes = 0x1 | 0x80;
        const uint backupSemantics = 0x02000000;
        return new LinkFreeFolder(
            path, OpenItself(path, listAndReadAttributes, FileShare.ReadWrite, backupSemantics, FileAttributes.Directory));
    }

    /// <summary>Returns the whole file.</summary>
    /// <param name="name">Without any folder.</param>
    /// <param name="maxBytes">Refused beyond this size, before anything is read.</param>
    /// <exception cref="IOException">Missing, unusable, too big, or a link.</exception>
    public byte[] Read(string name, int maxBytes)
    {
        const uint genericRead = 0x80000000;
        using var file = new FileStream(
            OpenItself(Path.Combine(_path, name), genericRead, FileShare.Read, 0, expected: 0), FileAccess.Read, bufferSize: 0);
        if (file.Length > maxBytes)
        {
            throw new IOException($"'{name}' has {file.Length} bytes, more than {maxBytes}.");
        }

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// Writes beside the target, then renames, so that a crash leaves either the old or the new file. A
    /// link in place of the target is replaced, not followed.
    /// </summary>
    /// <exception cref="IOException">Nothing was changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Nothing was changed.</exception>
    public void Write(string name, ReadOnlySpan<byte> bytes)
    {
        // Left by a process killed at the wrong time.
        foreach (var abandoned in Directory.EnumerateFiles(_path, $"{name}.*.tmp"))
        {
            File.Delete(abandoned);
        }

        // Nobody can prepare a link under a name that cannot be guessed.
        var temporaryPath = Path.Combine(_path, $"{name}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, Path.Combine(_path, name), overwrite: true);
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }

    public void Dispose() => _handle.Dispose();

    /// <summary>Opens the link itself if there is one, which is then refused.</summary>
    private static SafeFileHandle OpenItself(
        string path, uint access, FileShare share, uint flags, FileAttributes expected)
    {
        const uint openReparsePoint = 0x00200000;
        var handle = NativeMethods.CreateFile(path, access, share, 0, FileMode.Open, flags | openReparsePoint, 0);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            const int fileNotFound = 2;
            const int pathNotFound = 3;
            throw error is fileNotFound or pathNotFound
                ? new FileNotFoundException($"'{path}' does not exist.")
                : new IOException($"'{path}' cannot be opened.", new Win32Exception(error));
        }

        try
        {
            var kind = File.GetAttributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint);
            return kind == expected ? handle : throw new IOException($"'{path}' is not what was expected: {kind}.");
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
