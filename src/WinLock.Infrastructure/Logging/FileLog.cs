using System.Globalization;
using System.Text;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Logging;

/// <summary>
/// Log file flushed at every line, since the process can be killed at any time. Once full, it becomes
/// the previous file, which is replaced: the folder never exceeds two files.
/// </summary>
public sealed class FileLog : IEventLog, IDisposable
{
    public const int DefaultMaxBytes = 1024 * 1024;

    private const int MaxMessageLength = 4096;

    private readonly Lock _lock = new();
    private readonly string _path;
    private readonly string _previousPath;
    private readonly int _maxBytes;
    private FileStream? _stream;
    private bool _isDisposed;

    /// <param name="directory">Created if needed.</param>
    /// <param name="maxBytes">Size of a full file.</param>
    /// <param name="name">Name of the file, without extension. Two processes must not share one.</param>
    public FileLog(string directory, int maxBytes = DefaultMaxBytes, string name = "winlock")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        _path = Path.Combine(Path.GetFullPath(directory), $"{name}.log");
        _previousPath = Path.Combine(Path.GetFullPath(directory), $"{name}.previous.log");
        _maxBytes = maxBytes;
    }

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLock", "logs");

    public void Write(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Length > MaxMessageLength)
        {
            message = string.Concat(message.AsSpan(0, MaxMessageLength), " [...]");
        }

        var line = Encoding.UTF8.GetBytes(string.Create(
            CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}"));
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            try
            {
                _stream ??= Open(FileMode.Append);
                if (_stream.Length > 0 && _stream.Length + line.Length > _maxBytes)
                {
                    Rotate();
                }

                _stream.Write(line);
                _stream.Flush();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Nowhere to report it. The next message tries to open the file again.
                Close();
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            Close();
        }
    }

    private FileStream Open(FileMode mode)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        return new FileStream(_path, mode, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }

    private void Rotate()
    {
        Close();
        try
        {
            File.Move(_path, _previousPath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The previous file is open in another program: lose this content rather than grow.
        }

        _stream = Open(FileMode.Create);
    }

    private void Close()
    {
        try
        {
            _stream?.Dispose();
        }
        catch (IOException)
        {
            // The last bytes could not be written; there is nothing more to do with this file.
        }

        _stream = null;
    }
}
