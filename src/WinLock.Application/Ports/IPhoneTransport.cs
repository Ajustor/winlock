namespace WinLock.Application.Ports;

/// <summary>
/// Accepts the connections of phones, from now until the end of the process. Losing the link is not an
/// anomaly: it comes back by itself, and the Windows PIN remains.
/// </summary>
public interface IPhoneTransport
{
    /// <summary>Thread-safe.</summary>
    PhoneTransportState State { get; }

    /// <summary>Returns at once; to call only once.</summary>
    /// <param name="serve">
    /// Called from any thread for each connection, possibly several at once. It owns the stream, whose
    /// failures are always an <see cref="IOException"/>. It never throws.
    /// </param>
    void Start(Func<Stream, Task> serve);
}

public enum PhoneTransportState
{
    /// <summary>Starting, or restarting after a failure.</summary>
    Unavailable,
    NoAdapter,
    BluetoothOff,
    Listening,
}
