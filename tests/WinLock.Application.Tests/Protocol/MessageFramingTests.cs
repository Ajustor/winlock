using WinLock.Application.Protocol;
using WinLock.Application.Tests.Fakes;
using Xunit;

namespace WinLock.Application.Tests.Protocol;

public class MessageFramingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(256)]
    [InlineData(4096)]
    public async Task WrittenFrameIsReadBack(int length)
    {
        var body = Enumerable.Range(0, length).Select(i => (byte)i).ToArray();
        using var stream = new MemoryStream();

        await MessageFraming.WriteAsync(stream, body, Token);
        Assert.Equal(length + 4, stream.Length);
        stream.Position = 0;
        var result = await MessageFraming.ReadAsync(stream, Token);

        Assert.Equal(FrameStatus.Complete, result.Status);
        Assert.Equal(body, result.Body.ToArray());
        Assert.Equal(FrameStatus.EndOfStream, (await MessageFraming.ReadAsync(stream, Token)).Status);
    }

    [Fact]
    public async Task LengthIsBigEndian()
    {
        using var stream = new MemoryStream();

        await MessageFraming.WriteAsync(stream, new byte[258], Token);

        Assert.Equal([0, 0, 1, 2], stream.ToArray()[..4]);
    }

    [Fact]
    public async Task PartialReadsAreAssembled()
    {
        using var stream = new OneByteStream([0, 0, 0, 3, 7, 8, 9, 0, 0, 0, 1, 5]);

        Assert.Equal([7, 8, 9], (await MessageFraming.ReadAsync(stream, Token)).Body.ToArray());
        Assert.Equal([5], (await MessageFraming.ReadAsync(stream, Token)).Body.ToArray());
    }

    [Theory]
    [InlineData(0x00, 0x00, 0x00, 0x00)]
    [InlineData(0x00, 0x00, 0x10, 0x01)]
    [InlineData(0x7F, 0xFF, 0xFF, 0xFF)]
    [InlineData(0x80, 0x00, 0x00, 0x00)]
    [InlineData(0x80, 0x00, 0x00, 0x01)]
    [InlineData(0xFF, 0xFF, 0xFF, 0xFF)]
    public async Task InvalidLengthIsRefusedWithoutReadingTheBody(int b0, int b1, int b2, int b3)
    {
        using var stream = new MemoryStream([(byte)b0, (byte)b1, (byte)b2, (byte)b3, .. new byte[8000]]);

        var result = await MessageFraming.ReadAsync(stream, Token);

        Assert.Equal(FrameStatus.InvalidLength, result.Status);
        Assert.True(result.Body.IsEmpty);
        Assert.Equal(4, stream.Position);
    }

    [Theory]
    [InlineData(new byte[] { 0 })]
    [InlineData(new byte[] { 0, 0, 0 })]
    [InlineData(new byte[] { 0, 0, 0, 2 })]
    [InlineData(new byte[] { 0, 0, 0, 2, 1 })]
    public async Task TruncatedFrameIsReported(byte[] content)
    {
        using var stream = new MemoryStream(content);

        var result = await MessageFraming.ReadAsync(stream, Token);

        Assert.Equal(FrameStatus.Truncated, result.Status);
        Assert.True(result.Body.IsEmpty);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0, 0 })]
    [InlineData(new byte[] { 0, 0, 0, 2, 1 })]
    public async Task ReadIsCancellableAtAnyPoint(byte[] content)
    {
        using var stream = new SilentStream(content);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var read = MessageFraming.ReadAsync(stream, cancellation.Token);
        Assert.False(read.IsCompleted);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4097)]
    public async Task InvalidBodyIsNeverWritten(int length)
    {
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => MessageFraming.WriteAsync(stream, new byte[length], Token));
        Assert.Equal(0, stream.Length);
    }
}
