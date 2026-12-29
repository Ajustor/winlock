using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class FailureLimiterTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FailureLimiter _limiter;

    public FailureLimiterTests() => _limiter = new FailureLimiter(_time);

    [Fact]
    public void BlocksAtTheFifthFailure()
    {
        Fail(4);
        Assert.False(_limiter.IsBlocked);

        Fail(1);
        Assert.True(_limiter.IsBlocked);
    }

    [Fact]
    public void BlocksForExactly60SecondsThenStartsFromZero()
    {
        Fail(5);
        _time.Advance(TimeSpan.FromSeconds(60) - TimeSpan.FromTicks(1));
        Assert.True(_limiter.IsBlocked);

        _time.Advance(TimeSpan.FromTicks(1));
        Assert.False(_limiter.IsBlocked);

        Fail(4);
        Assert.False(_limiter.IsBlocked);
        Fail(1);
        Assert.True(_limiter.IsBlocked);
    }

    [Fact]
    public void FailuresDuringTheBlockNeitherExtendItNorCountLater()
    {
        Fail(5);
        _time.Advance(TimeSpan.FromSeconds(59));
        Fail(5);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.False(_limiter.IsBlocked);
        Fail(4);
        Assert.False(_limiter.IsBlocked);
    }

    [Fact]
    public void SuccessClearsTheFailures()
    {
        Fail(4);
        Assert.True(_limiter.TryRecordSuccess());
        Fail(4);

        Assert.False(_limiter.IsBlocked);
    }

    [Fact]
    public void SuccessDuringTheBlockIsRefusedAndDoesNotLiftIt()
    {
        Fail(5);

        Assert.False(_limiter.TryRecordSuccess());
        Assert.True(_limiter.IsBlocked);
    }

    [Fact]
    public void ConcurrentFailuresAreAllCounted()
    {
        Parallel.For(0, 5, _ => _limiter.RecordFailure());

        Assert.True(_limiter.IsBlocked);
    }

    private void Fail(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _limiter.RecordFailure();
        }
    }
}
