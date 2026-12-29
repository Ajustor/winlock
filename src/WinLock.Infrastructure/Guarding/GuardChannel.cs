using System.Collections.Concurrent;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Guarding;

/// <summary>Exchanges messages on a connected pipe whose other end has been verified. Never blocks.</summary>
internal sealed class GuardChannel : IDisposable
{
    private readonly Stream _pipe;
    private readonly Action _changed;
    private readonly IEventLog _log;
    private readonly ConcurrentQueue<GuardMessage> _received = [];
    private readonly Lock _lock = new();
    private bool _isWriting;
    private GuardMessage? _next;
    private volatile bool _isClosed;
    private volatile bool _isDisposed;

    /// <param name="pipe">Disposed with this object.</param>
    /// <param name="changed">Called from any thread after a message, or once the channel is closed.</param>
    /// <param name="log">Diagnostic log.</param>
    public GuardChannel(Stream pipe, Action changed, IEventLog log)
    {
        _pipe = pipe;
        _changed = changed;
        _log = log;
        _ = Task.Run(ReadAsync);
    }

    /// <summary>Nothing more will be received, now or later.</summary>
    public bool IsClosed => _isClosed && _received.IsEmpty;

    public bool TryReceive(out GuardMessage message) => _received.TryDequeue(out message);

    /// <summary>
    /// The last message given always leaves. One still waiting for a slow write is replaced: each message
    /// carries the whole state, and an order must not wait for the next beat.
    /// </summary>
    public void Send(GuardMessage message)
    {
        lock (_lock)
        {
            if (_isWriting)
            {
                _next = message;
                return;
            }

            _isWriting = true;
        }

        _ = WriteAsync(message);
    }

    public void Dispose()
    {
        _isDisposed = true;
        _pipe.Dispose();
    }

    private async Task WriteAsync(GuardMessage message)
    {
        try
        {
            GuardMessage? current = message;
            while (current is { } sent)
            {
                await _pipe.WriteAsync(sent.Encode()).ConfigureAwait(false);
                lock (_lock)
                {
                    current = _next;
                    _next = null;
                    _isWriting = current is not null;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The reading side reports the end of the channel. Nothing can be sent any more.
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
