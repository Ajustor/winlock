using Xunit;

namespace WinLock.Domain.Tests;

public class PcIdTests
{
    [Fact]
    public void CreatedIdsAreRandomAnd16BytesLong()
    {
        var first = PcId.Create();

        Assert.Equal(16, first.Bytes.Length);
        Assert.False(first.Bytes.SequenceEqual(PcId.Create().Bytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(17)]
    public void WrongLengthIsRefused(int length) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new PcId(new byte[length]));
}
