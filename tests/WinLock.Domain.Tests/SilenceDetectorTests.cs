using WinLock.TestSupport;
using Xunit;

namespace WinLock.Domain.Tests;

public class SilenceDetectorTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);

    private readonly FakeTimeProvider _time = new();
    private readonly SilenceDetector _silence;

    public SilenceDetectorTests() => _silence = new SilenceDetector(_time);

    [Fact]
    public void SilenceIsMeasuredFromTheLastBeat()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), Run(TimeSpan.FromSeconds(1)));

        _silence.OnBeat();
        Assert.Equal(TimeSpan.Zero, _silence.Measure());
        Assert.Equal(SilenceDetector.Limit - Step, Run(SilenceDetector.Limit - Step));
        Assert.Equal(SilenceDetector.Limit, Run(Step));
    }

    [Fact]
    public void SleepIsNotASilence()
    {
        Run(TimeSpan.FromSeconds(2.5));

        _time.Advance(TimeSpan.FromHours(8));

        // The other process wakes up too, maybe later: it gets the whole limit again.
        Assert.Equal(TimeSpan.Zero, _silence.Measure());
        Assert.True(Run(SilenceDetector.Limit - Step) < SilenceDetector.Limit);
        Assert.Equal(SilenceDetector.Limit, Run(Step));
    }

    [Fact]
    public void LateMeasuresUnderLoadStillCount()
    {
        _time.Advance(SilenceDetector.PauseThreshold);
        Assert.Equal(SilenceDetector.PauseThreshold, _silence.Measure());

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(SilenceDetector.Limit, _silence.Measure());
    }

    private TimeSpan Run(TimeSpan duration)
    {
        var silence = TimeSpan.Zero;
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += Step)
        {
            _time.Advance(Step);
            silence = _silence.Measure();
        }

        return silence;
    }
}
