namespace WinLock.Application.Ports;

public interface IPowerManager
{
    /// <summary>Prevents automatic sleep and display off, or throws.</summary>
    void KeepAwake();

    /// <summary>Does nothing if <see cref="KeepAwake"/> is not in effect.</summary>
    void AllowSleep();
}
