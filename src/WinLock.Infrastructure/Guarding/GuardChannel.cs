using System.Collections.Concurrent;
using System.IO.Pipes;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Guarding;

/// <summary>Exchanges messages on a connected pipe whose other end has been verified. Never blocks.</summary>
internal sealed class GuardChannel : IDisposable
{
    private readonly PipeStream _pipe;
    private readonly Action _changed;
    private readonly IEventLog _log;
    private readonly ConcurrentQueue<GuardMessage> _received = [];
    private Task _writing = Task.CompletedTask;
    private volatile bool _isClosed;
    private volatile bool _isDisposed;

    /// <param name="pipe">Disposed with this object.</param>
    /// <param name="changed">Called from any thread after a message, or once the channel is closed.</param>
    /// <param name="log">Diagnostic log.</param>
    public GuardChannel(PipeStream pipe, Action changed, IEventLog log)
    {
        _pipe = pipe;
        _changed = changed;
        _log = log;
        _ = Task.Run(ReadAsync);
    }

    /// <summary>Nothing more will be received, now or later.</summary>
    public bool IsClosed => _isClosed && _received.IsEmpty;

    public bool TryReceive(out GuardMessage message) => _received.TryDequeue(out message);

    /// <summary>Always called from the same thread.</summary>
    public void Send(GuardMessage message)
    {
        // The other end no longer reads: its silence will tell. The next message carries the same state.
        if (_isClosed || !_writing.IsCompleted)
        {
            return;
        }

        _writing = WriteAsync(message.Encode());
    }

    public void Dispose()
    {
        _isDisposed = true;
        _pipe.Dispose();
    }

    private async Task WriteAsync(byte[] bytes)
    {
        try
        {
            await _pipe.WriteAsync(bytes).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The reading side reports the end of the channel.
        }
    }

    private async Task ReadAsync()
    {
        var buffer = new byte[GuardMessage.Size];
        try
        {
            while (true)
            {
                await _pipe.ReadExactlyAsync(buffer).ConfigureAwait(false);
                _received.Enqueue(GuardMessage.Decode(buffer));
                _changed();
            }
        }
        catch (Exception exception)
        {
            if (!_isDisposed && exception is not EndOfStreamException)
            {
                _log.Write($"Guard channel: {exception.Message}");
            }
        }

        _isClosed = true;
        _changed();
    }
}
