namespace WinLock.Application.Ports;

/// <summary>
/// Diagnostic log. Never write which key was pressed, typed text or a window title.
/// </summary>
public interface IEventLog
{
    /// <summary>Thread-safe. Never throws: a full disk must not stop a lock.</summary>
    void Write(string message);
}
