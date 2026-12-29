using WinLock.Infrastructure.Session;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Session;

/// <summary>The Windows call is replaced: no test locks the session.</summary>
public class WindowsLockRequestTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly MemoryLog _log = new();
    private readonly WindowsLockRequest _request;
    private int _calls;
    private int _error;

    public WindowsLockRequestTests() => _request = new WindowsLockRequest(
        _time,
        () =>
        {
            _calls++;
            return _error;
        },
        _log);

    [Fact]
    public void NothingIsAskedWithoutARequest()
    {
        _request.Tick();

        Assert.False(_request.IsPending);
        Assert.Equal(0, _calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void IsRepeatedEvery500MillisecondsUntilConfirmed(int error)
    {
        _error = error;
        _request.Request();
        _request.Tick();
        Assert.Equal(1, _calls);

        _time.Advance(TimeSpan.FromMilliseconds(499));
        _request.Tick();
        Assert.Equal(1, _calls);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        _request.Tick();
        Assert.Equal(2, _calls);

        _request.OnSessionLocked();
        _time.Advance(TimeSpan.FromSeconds(10));
        _request.Tick();
        Assert.False(_request.IsPending);
        Assert.Equal(2, _calls);
    }

    [Fact]
    public void UnlockDoesNotCancelAPendingRequest()
    {
        _request.Request();
        _request.OnSessionUnlocked();
        _request.Tick();

        Assert.True(_request.IsPending);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void RequestMadeAfterWindowsLockedDoesNotLockAgainAfterThePin()
    {
        _request.OnSessionLocked();
        _request.Request();
        _request.Tick();
        _request.OnSessionUnlocked();
        _request.Tick();

        Assert.False(_request.IsPending);
        Assert.Equal(0, _calls);
    }

    [Fact]
    public void ANewRequestIsMadeImmediately()
    {
        _request.Request();
        _request.Tick();
        _request.OnSessionLocked();
        _request.OnSessionUnlocked();

        _request.Request();
        _request.Tick();

        Assert.Equal(2, _calls);
    }

    [Fact]
    public void AnEndlessRefusalDoesNotFloodTheLog()
    {
        _error = 5;
        _request.Request();
        for (var i = 0; i < 500; i++)
        {
            _request.Tick();
            _time.Advance(WindowsLockRequest.RetryPeriod);
        }

        Assert.Equal(500, _calls);
        Assert.Equal(5, _log.Messages.Count);
    }
}
