using System.Threading.Channels;
using WinLock.Infrastructure.Guarding;
using Xunit;

namespace WinLock.Infrastructure.Tests.Guarding;

public sealed class GuardChannelTests
{
    [Fact]
    public async Task AnOrderGivenDuringASlowWriteStillLeaves()
    {
        var pipe = new SlowPipe();
        using var channel = new GuardChannel(pipe, () => { }, new MemoryLog());
        var beat = new GuardMessage(0, IsArmed: false);
        var order = new GuardMessage(1, IsArmed: true);

        channel.Send(beat);
        channel.Send(beat);
        channel.Send(order);

        Assert.Equal(beat, await pipe.CompleteWriteAsync());
        Assert.Equal(order, await pipe.CompleteWriteAsync());

        // Nothing is left over, and the channel still works.
        channel.Send(beat);
        Assert.Equal(beat, await pipe.CompleteWriteAsync());
    }

    /// <summary>Each write lasts until the test completes it. Nothing is ever received.</summary>
    private sealed class SlowPipe : MemoryStream
    {
        private readonly Channel<(GuardMessage Message, TaskCompletionSource Done)> _writes =
            Channel.CreateUnbounded<(GuardMessage, TaskCompletionSource)>();

        public async Task<GuardMessage> CompleteWriteAsync()
        {
            var (message, done) = await _writes.Reader.ReadAsync(TestContext.Current.CancellationToken)
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            done.SetResult();
            return message;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _writes.Writer.TryWrite((GuardMessage.Decode(buffer.Span), done));
            await done.Task;
        }
    }
}
