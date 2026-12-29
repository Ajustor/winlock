using WinLock.Application.Protocol;

namespace WinLock.Application.Connections;

/// <summary>
/// One connection of a phone. No wait is unlimited and none relies on the stream honouring the
/// cancellation: closing the stream, last, ends whatever is left behind.
/// </summary>
internal sealed class PhoneConnection : IDisposable
{
    private readonly Stream _stream;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _ended = new();

    /// <param name="stream">Closed with this object.</param>
    /// <param name="time">Clock.</param>
    public PhoneConnection(Stream stream, TimeProvider time)
    {
        _stream = stream;
        _time = time;
        Ended = _ended.Token;
    }

    /// <summary>Cancelled when nothing more can be exchanged: the phone left, or was sent away.</summary>
    public CancellationToken Ended { get; }

    /// <summary>Thread-safe, even after the disposal.</summary>
    public void Abort()
    {
        try
        {
            _ended.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already over.
        }
    }

    public void Dispose()
    {
        Abort();
        _ended.Dispose();
        _stream.Dispose();
    }

    /// <summary>Returns null if no complete frame came in time, or if the link failed.</summary>
    public async Task<FrameReadResult?> ReadFrameAsync(CancellationToken deadline)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline, Ended);
        try
        {
            return await MessageFraming.ReadAsync(_stream, stop.Token).WaitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsLinkFailure(exception))
        {
            return null;
        }
    }

    /// <summary>Returns false if the message could not be sent in time.</summary>
    public async Task<bool> TrySendAsync(PcMessage message, TimeSpan timeout)
    {
        using var deadline = new CancellationTokenSource(timeout, _time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, Ended);
        try
        {
            await MessageFraming.WriteAsync(_stream, MessageCodec.Encode(message), stop.Token)
                .WaitAsync(stop.Token)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (IsLinkFailure(exception))
        {
            return false;
        }
    }

    /// <summary>
    /// Cancels <see cref="Ended"/> when the phone leaves. A phone has nothing more to send after its
    /// request: anything it sends ends the connection too. No frame can be read afterwards.
    /// </summary>
    public void WatchEnd() => _ = WatchEndAsync();

    /// <summary>Waits for the phone to leave, so that closing cannot discard the last message.</summary>
    public async Task WaitForEndAsync(TimeSpan timeout)
    {
        try
        {
            await Task.Delay(timeout, _time, Ended).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The phone has read the message and left.
        }
    }

    private static bool IsLinkFailure(Exception exception) =>
        exception is IOException or ObjectDisposedException or OperationCanceledException;

    private async Task WatchEndAsync()
    {
        try
        {
            _ = await _stream.ReadAsync(new byte[1], Ended).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsLinkFailure(exception))
        {
            // Same meaning as the end of the stream.
        }

        Abort();
    }
}
