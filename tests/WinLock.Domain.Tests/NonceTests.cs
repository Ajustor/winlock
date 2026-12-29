using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class NonceTests
{
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void CreatedNoncesAreRandomAnd32BytesLong()
    {
        var first = Nonce.Create(_time);
        var second = Nonce.Create(_time);

        Assert.Equal(32, first.Bytes.Length);
        Assert.False(first.Bytes.SequenceEqual(second.Bytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void WrongLengthIsRefused(int length) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Nonce(new byte[length], _time));

    [Fact]
    public void IsAcceptedOnceOnly()
    {
        var nonce = Nonce.Create(_time);

        Assert.Equal(NonceConsumption.Accepted, nonce.Consume());
        Assert.Equal(NonceConsumption.AlreadyUsed, nonce.Consume());
    }

    [Fact]
    public void IsValidUntilJustBefore30Seconds()
    {
        var nonce = Nonce.Create(_time);
        _time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));

        Assert.Equal(NonceConsumption.Accepted, nonce.Consume());
    }

    [Fact]
    public void ExpiresAt30SecondsAndIsConsumedByTheLateAttempt()
    {
        var nonce = Nonce.Create(_time);
        _time.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(NonceConsumption.Expired, nonce.Consume());
        Assert.Equal(NonceConsumption.AlreadyUsed, nonce.Consume());
    }

    [Fact]
    public void ConcurrentAttemptsAreAcceptedOnceOnly()
    {
        for (var round = 0; round < 200; round++)
        {
            var nonce = Nonce.Create(_time);
            var accepted = 0;

            Parallel.For(0, 16, _ =>
            {
                if (nonce.Consume() == NonceConsumption.Accepted)
                {
                    Interlocked.Increment(ref accepted);
                }
            });

            Assert.Equal(1, accepted);
        }
    }
}
