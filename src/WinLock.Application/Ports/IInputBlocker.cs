namespace WinLock.Application.Ports;

/// <summary>
/// Drops the physical keyboard and mouse input, and lets the simulated input through.
/// Called from any thread, one call at a time.
/// </summary>
public interface IInputBlocker
{
    /// <summary>Raised from any thread when the blocking stopped by itself.</summary>
    event Action<string>? Failed;

    /// <summary>Returns once the input is blocked, or throws.</summary>
    void Block();

    /// <summary>Returns once the input passes again, or throws. Does nothing if it is not blocked.</summary>
    void Unblock();
}
