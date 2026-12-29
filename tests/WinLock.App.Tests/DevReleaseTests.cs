using WinLock.App.Startup;
using Xunit;

namespace WinLock.App.Tests;

public class DevReleaseTests
{
    [Fact]
    public void NothingHappensUntilArmed() => Assert.Null(new DevRelease(1, () => { }).RemainingSeconds);

    [Fact]
    public void TerminatesAfterTheDelayOfTheFirstLock()
    {
        using var terminated = new CountdownEvent(2);
        var release = new DevRelease(1, () => terminated.Signal());

        release.Arm();
        Assert.Equal(1, release.RemainingSeconds);
        Assert.Equal(2, terminated.CurrentCount);
        release.Arm();

        Assert.True(terminated.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        Assert.Equal(0, release.RemainingSeconds);
    }

    [Fact]
    public void TheDelayIsBoundedAgain()
    {
        var release = new DevRelease(int.MaxValue, () => { });

        release.Arm();

        Assert.InRange(release.RemainingSeconds!.Value, 1, AppOptions.MaxReleaseSeconds);
    }
}
