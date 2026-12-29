namespace WinLock.Application.Ports;

/// <summary>Black windows covering every monitor. Called from any thread, one call at a time.</summary>
public interface ILockScreen
{
    /// <summary>Raised from any thread when a monitor may no longer be covered.</summary>
    event Action<string>? Failed;

    /// <summary>
    /// Returns once every monitor is covered. If it throws, the monitors that could be covered stay
    /// covered until <see cref="Hide"/>.
    /// </summary>
    void Show();

    /// <summary>Does nothing if nothing is shown.</summary>
    void Hide();
}
