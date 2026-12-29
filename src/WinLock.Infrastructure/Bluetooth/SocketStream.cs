using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace WinLock.Infrastructure.Bluetooth;

/// <summary>
/// Both directions of a WinRT socket as one stream. Every failure is an <see cref="IOException"/>,
/// whatever WinRT throws. Asynchronous only.
/// </summary>
internal sealed class SocketStream : Stream
{
    private readonly IDisposable _socket;
    private readonly Stream _input;
    private readonly Stream _output;

    /// <param name="socket">Closed with this object.</param>
    public SocketStream(StreamSocket socket)
        : this(socket, socket.InputStream, socket.OutputStream)
    {
    }

    /// <param name="socket">Closed with this object.</param>
    /// <param name="input">Received bytes.</param>
    /// <param name="output">Bytes to send.</param>
    internal SocketStream(IDisposable socket, IInputStream input, IOutputStream output)
    {
        _socket = socket;

        // Without buffer: a read returns what has arrived, and a write leaves at once.
        _input = input.AsStreamForRead(0);
        _output = output.AsStreamForWrite(0);
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!IsExpected(exception))
        {
            throw new IOException("Bluetooth read failed.", exception);
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            await _output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!IsExpected(exception))
        {
            throw new IOException("Bluetooth write failed.", exception);
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>Nothing is buffered.</summary>
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override void Flush() => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _socket.Dispose();
        }

        base.Dispose(disposing);
    }

    private static bool IsExpected(Exception exception) => exception is IOException or OperationCanceledException;
}
