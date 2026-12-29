using WinLock.Infrastructure.Guarding;
using Xunit;

namespace WinLock.Infrastructure.Tests.Guarding;

public class GuardMessageTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(int.MaxValue, true)]
    public void MessagesSurviveTheJourney(int sequence, bool isArmed)
    {
        var message = new GuardMessage(sequence, isArmed);

        Assert.Equal(message, GuardMessage.Decode(message.Encode()));
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 1, 1, 0, 0, 0 })]
    [InlineData(new byte[] { 2, 1, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 1, 2, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 1, 1, 0, 0, 0, 0, 0 })]
    public void AnythingElseIsRefused(byte[] bytes) =>
        Assert.Throws<InvalidDataException>(() => GuardMessage.Decode(bytes));
}
