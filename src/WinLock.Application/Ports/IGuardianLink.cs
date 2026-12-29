namespace WinLock.Application.Ports;

/// <summary>
/// Guardian: another process, which locks Windows if this one stops or no longer answers while the
/// guardian is armed. Called from any thread.
/// </summary>
public interface IGuardianLink
{
    /// <summary>Raised from any thread when the guardian stopped or went silent while armed.</summary>
    event Action<string>? Failed;

    /// <summary>
    /// Returns once the guardian has confirmed that it is armed, or throws: the lock is then not
    /// protected against the end of this process.
    /// </summary>
    void Arm();

    /// <summary>
    /// The session is legitimately unlocked: from now on, the end of this process is harmless. Throws
    /// if the guardian does not confirm in time; it may then lock Windows for nothing.
    /// </summary>
    void Disarm();
}
