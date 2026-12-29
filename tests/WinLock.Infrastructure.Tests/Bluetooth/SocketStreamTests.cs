using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Storage.Streams;
using WinLock.Infrastructure.Bluetooth;
using Xunit;

namespace WinLock.Infrastructure.Tests.Bluetooth;

/// <summary>On WinRT memory streams: no socket is opened.</summary>
public sealed class SocketStreamTests : IDisposable
{
    private readonly InMemoryRandomAccessStream _input = new();
    private readonly InMemoryRandomAccessStream _output = new();
    private readonly SocketStream _stream;

    public SocketStreamTests() => _stream = new SocketStream(_input, _input.GetInputStreamAt(0), _output.GetOutputStreamAt(0));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _stream.Dispose();
        _input.Dispose();
        _output.Dispose();
    }

    [Fact]
    public async Task AReadReturnsWhatHasArrivedThenTheEnd()
    {
        await _input.WriteAsync(new byte[] { 1, 2, 3 }.AsBuffer());
        var buffer = new byte[10];

        Assert.Equal(3, await _stream.ReadAsync(buffer, Token));
        Assert.Equal([1, 2, 3], buffer[..3]);
        Assert.Equal(0, await _stream.ReadAsync(buffer, Token));
    }

    [Fact]
    public async Task AWriteLeavesWithoutAFlush()
    {
        await _stream.WriteAsync(new byte[] { 4, 5 }, Token);

        Assert.Equal(2UL, _output.Size);
    }

    [Fact]
    public async Task EveryFailureIsAnIoException()
    {
        using var broken = new SocketStream(_input, new BrokenStream(), new BrokenStream());

        await Assert.ThrowsAsync<IOException>(async () => _ = await broken.ReadAsync(new byte[1], Token));
        await Assert.ThrowsAsync<IOException>(async () => await broken.WriteAsync(new byte[1], Token));
    }

    [Fact]
    public async Task ClosingClosesTheSocket()
    {
        _stream.Dispose();

        await Assert.ThrowsAnyAsync<Exception>(async () => await _input.WriteAsync(new byte[1].AsBuffer()));
    }

    private sealed class BrokenStream : IInputStream, IOutputStream
    {
        public Windows.Foundation.IAsyncOperationWithProgress<IBuffer, uint> ReadAsync(
            IBuffer buffer, uint count, InputStreamOptions options) => throw new InvalidOperationException("read");

        public Windows.Foundation.IAsyncOperationWithProgress<uint, uint> WriteAsync(IBuffer buffer) =>
            throw new InvalidOperationException("write");

        public Windows.Foundation.IAsyncOperation<bool> FlushAsync() => throw new InvalidOperationException("flush");

        public void Dispose()
        {
        }
    }
}
