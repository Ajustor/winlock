using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class PairingWindowTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly PairingWindow _window;

    public PairingWindowTests() => _window = new PairingWindow(_time);

    [Fact]
    public void IsClosedByDefault()
    {
        Assert.False(_window.IsOpen);
        Assert.False(_window.TryBegin(out _));
    }

    [Fact]
    public void TellsTheRemainingTime()
    {
        Assert.Equal(TimeSpan.Zero, _window.Remaining);

        _window.Open();
        Assert.Equal(PairingWindow.Duration, _window.Remaining);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(TimeSpan.FromSeconds(90), _window.Remaining);
        _time.Advance(TimeSpan.FromSeconds(100));
        Assert.Equal(TimeSpan.Zero, _window.Remaining);

        _window.Open();
        _window.Close();
        Assert.Equal(TimeSpan.Zero, _window.Remaining);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExpiresAfter2MinutesEvenIfTheTimerIsLate(bool timersEnabled)
    {
        _time.TimersEnabled = timersEnabled;
        _window.Open();
        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        Assert.True(_window.IsOpen);
        Assert.True(_window.TryBegin(out var request));

        _time.Advance(TimeSpan.FromTicks(1));

        Assert.False(_window.IsOpen);
        Assert.Equal(timersEnabled, request.WindowClosed.IsCancellationRequested);
        Assert.False(request.TryClose());
        request.Dispose();
        Assert.False(_window.TryBegin(out _));
    }

    [Fact]
    public void ServesOneRequestAtATime()
    {
        _window.Open();
        Assert.True(_window.TryBegin(out var first));
        Assert.False(_window.TryBegin(out _));

        first.Dispose();

        Assert.True(_window.TryBegin(out var second));
        first.Dispose();
        Assert.False(_window.TryBegin(out _));
        second.Dispose();
    }

    [Fact]
    public void ClosingCancelsTheRequestInProgress()
    {
        _window.Open();
        Assert.True(_window.TryBegin(out var request));

        _window.Close();

        Assert.True(request.WindowClosed.IsCancellationRequested);
        Assert.False(request.TryClose());
        request.Dispose();
    }

    [Fact]
    public void ReopeningInvalidatesTheRequestInProgress()
    {
        _window.Open();
        Assert.True(_window.TryBegin(out var stale));

        _window.Open();

        Assert.True(stale.WindowClosed.IsCancellationRequested);
        Assert.False(stale.TryClose());
        Assert.True(_window.TryBegin(out var current));
        stale.Dispose();
        Assert.False(_window.TryBegin(out _));
        Assert.True(current.TryClose());
        current.Dispose();
    }

    [Fact]
    public void ARequestClosesTheWindowOnce()
    {
        _window.Open();
        Assert.True(_window.TryBegin(out var request));

        Assert.True(request.TryClose());
        Assert.False(request.TryClose());
        request.Dispose();

        Assert.False(_window.IsOpen);
        Assert.False(_window.TryBegin(out _));
    }
}
