using Windows.Devices.Bluetooth;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>
/// Tells a phone that does not answer from a PC that cannot ask. Windows does not document what it returns
/// for an absent device: whatever it returns, a miss also needs the radio of the PC to be on, before and
/// after the question.
/// </summary>
public sealed class BluetoothPresence : IPhonePresence
{
    /// <summary>
    /// Longest wait for the phone. Answers took 1.4 to 5.6 s, and an adapter gives up calling an absent
    /// device after about 5 s by default.
    /// </summary>
    internal static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Windows may keep a question longer than <see cref="QueryTimeout"/>, whatever is asked of it. It is then
    /// not asked again: the next probes wait for the same one. Past this limit, Windows itself is stuck.
    /// </summary>
    internal static readonly TimeSpan MaxQueryAge = TimeSpan.FromSeconds(60);

    /// <summary>Longest wait for the state of the radio.</summary>
    internal static readonly TimeSpan RadioTimeout = TimeSpan.FromSeconds(3);

    private readonly IPhoneQuery _query;
    private readonly TimeProvider _time;
    private readonly IEventLog _log;
    private Question? _question;
    private Task _pendingRadio = Task.CompletedTask;
    private string? _lastResult;

    public BluetoothPresence(IEventLog log)
        : this(new WindowsPhoneQuery(), TimeProvider.System, log)
    {
    }

    internal BluetoothPresence(IPhoneQuery query, TimeProvider time, IEventLog log)
    {
        _query = query;
        _time = time;
        _log = log;
    }

    public async Task<PhoneProbe> ProbeAsync(BluetoothAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (_question is { Reply.IsCompleted: false } pending
            && (pending.Address != address || _time.GetElapsedTime(pending.AskedAt) >= MaxQueryAge))
        {
            return Report(PhoneProbe.Inconclusive, "the previous question has not ended");
        }

        if (!await IsRadioOnAsync(cancellationToken).ConfigureAwait(false))
        {
            return Report(PhoneProbe.Inconclusive, "the radio is not on");
        }

        var (probe, result) = await AskAsync(address, cancellationToken).ConfigureAwait(false);
        return probe == PhoneProbe.Missed && !await IsRadioOnAsync(cancellationToken).ConfigureAwait(false)
            ? Report(PhoneProbe.Inconclusive, $"{result}, and the radio is no longer on")
            : Report(probe, result);
    }

    /// <summary>
    /// Meaning of an answer, from the documentation of <see cref="BluetoothError"/>
    /// (learn.microsoft.com/uwp/api/windows.devices.bluetooth.bluetootherror).
    /// </summary>
    internal static PhoneProbe Classify(PhoneReply reply) => reply.Error switch
    {
        // "The operation was successfully completed or serviced." It must also show something that only the
        // phone can give: a service, or a link, which was there after each measured answer.
        BluetoothError.Success => reply.Services > 0 || reply.IsConnected ? PhoneProbe.Answered : PhoneProbe.Missed,

        // "The remote device is not connected."
        BluetoothError.DeviceNotConnected => PhoneProbe.Missed,

        // "An unexpected error has occurred." In doubt, a miss: nothing says that an absent phone is not
        // reported this way, and the lock would then never happen, without anyone knowing. The opposite
        // error is limited: it takes three in a row, with the radio on and the service running, after an answer.
        BluetoothError.OtherError => PhoneProbe.Missed,

        // RadioNotAvailable: "the Bluetooth radio has been turned off". ResourceInUse: "the necessary
        // resources are currently in use". DisabledByPolicy, DisabledByUser, ConsentRequired: not allowed.
        // NotSupported, TransportNotSupported: not possible with this radio. All about the PC.
        _ => PhoneProbe.Inconclusive,
    };

    /// <summary>
    /// The documentation lists no exception for this call. Only the codes that Windows documents for a
    /// device that does not answer are misses; anything else may come from the PC.
    /// </summary>
    internal static PhoneProbe Classify(Exception exception) => exception.HResult switch
    {
        // ERROR_DEVICE_NOT_CONNECTED: "The device is not connected."
        unchecked((int)0x8007048F) => PhoneProbe.Missed,

        // WSAETIMEDOUT: "The I/O timed out at the Bluetooth radio level (PAGE_TIMEOUT)."
        // (learn.microsoft.com/windows/win32/bluetooth/bluetooth-and-connect)
        unchecked((int)0x8007274C) => PhoneProbe.Missed,

        // ERROR_SEM_TIMEOUT and ERROR_TIMEOUT: the same, from other layers.
        unchecked((int)0x80070079) or unchecked((int)0x800705B4) => PhoneProbe.Missed,
        _ => PhoneProbe.Inconclusive,
    };

    private async Task<(PhoneProbe Probe, string Result)> AskAsync(
        BluetoothAddress address, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(QueryTimeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        try
        {
            if (_question is not { Reply.IsCompleted: false } question)
            {
                // Not cancelled with this wait, but with the watch: the next probe may still need the answer.
                question = new Question(address, _time.GetTimestamp(), _query.QueryAsync(address, cancellationToken));
                _question = question;
            }

            return await question.Reply.WaitAsync(stop.Token).ConfigureAwait(false) is { } reply
                ? (Classify(reply), Describe(reply))
                : (PhoneProbe.Inconclusive, "the phone is no longer paired in Windows");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // The phone, unless the radio does not answer either.
            return (PhoneProbe.Missed, "no answer in time");
        }
        catch (Exception exception)
        {
            return (Classify(exception), $"{exception.GetType().Name} (0x{exception.HResult:X8})");
        }
    }

    /// <summary>False if Windows does not answer.</summary>
    private async Task<bool> IsRadioOnAsync(CancellationToken cancellationToken)
    {
        if (!_pendingRadio.IsCompleted)
        {
            return false;
        }

        using var deadline = new CancellationTokenSource(RadioTimeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        try
        {
            var radio = _query.IsRadioOnAsync(stop.Token);
            _pendingRadio = radio;
            return await radio.WaitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static string Describe(PhoneReply reply) =>
        $"{reply.Error}, {(reply.Services > 0 ? "services" : "no service")}, {(reply.IsConnected ? "" : "not ")}connected";

    /// <summary>Written only when it changes: this is what tells how Windows reports an absent phone.</summary>
    private PhoneProbe Report(PhoneProbe probe, string result)
    {
        result = $"Phone probe: {probe} ({result}).";
        if (result != _lastResult)
        {
            _lastResult = result;
            _log.Write(result);
        }

        return probe;
    }

    private sealed record Question(BluetoothAddress Address, long AskedAt, Task<PhoneReply?> Reply);
}
