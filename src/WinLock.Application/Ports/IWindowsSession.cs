namespace WinLock.Application.Ports;

/// <summary>
/// Windows session of the user. No method blocks. Events are raised in the order Windows reported
/// them, from any thread: handlers must not block.
/// </summary>
public interface IWindowsSession
{
    /// <summary>Windows locked the session, whoever asked for it.</summary>
    event Action? Locked;

    /// <summary>The user opened the session with a PIN or biometrics.</summary>
    event Action? Unlocked;

    /// <summary>
    /// Ctrl+Alt+Del or a UAC prompt took over the screen. Raised once per
    /// <see cref="StartWatchingDesktop"/>, immediately if it is already the case.
    /// </summary>
    event Action? SecureDesktopShown;

    /// <summary>The session can no longer be watched reliably.</summary>
    event Action<string>? Failed;

    void StartWatchingDesktop();

    void StopWatchingDesktop();

    /// <summary>
    /// Asks for the real Windows lock, again and again until <see cref="Locked"/>: Windows can
    /// accept a request and ignore it.
    /// </summary>
    void RequestLock();
}
