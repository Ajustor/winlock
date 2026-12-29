using WinLock.Domain;

namespace WinLock.Application.Ports;

/// <summary>Asks a phone whether it is there. Its application does not need to run.</summary>
public interface IPhonePresence
{
    /// <summary>
    /// One question, one at a time. It ends by itself after a bounded time, and a failure is a result, not
    /// an exception.
    /// </summary>
    /// <param name="address">Never log it.</param>
    /// <param name="cancellationToken">The answer no longer matters.</param>
    Task<PhoneProbe> ProbeAsync(BluetoothAddress address, CancellationToken cancellationToken);
}

public enum PhoneProbe
{
    /// <summary>The PC could not really ask: this says nothing about the phone.</summary>
    Inconclusive,

    /// <summary>The PC asked, and the phone did not answer.</summary>
    Missed,
    Answered,
}
