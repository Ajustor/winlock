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
    public void TheGuardianIsToldBeforeTheEnd()
    {
        var calls = new List<string>();

        DevRelease.Terminate(() => calls.Add("announce"), () => calls.Add("kill"), TimeSpan.FromSeconds(20));

        Assert.Equal(["announce", "kill"], calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheEndDoesNotDependOnTheAnnouncement(bool fails)
    {
        using var never = new ManualResetEventSlim();
        var isKilled = false;

        DevRelease.Terminate(
            () =>
            {
                if (fails)
                {
                    throw new TimeoutException();
                }

                never.Wait(TimeSpan.FromSeconds(20));
            },
            () => isKilled = true,
            TimeSpan.FromMilliseconds(50));

        Assert.True(isKilled);
        never.Set();
    }

    [Fact]
    public void TheDelayIsBoundedAgain()
    {
        var release = new DevRelease(int.MaxValue, () => { });

        release.Arm();

        Assert.InRange(release.RemainingSeconds!.Value, 1, AppOptions.MaxReleaseSeconds);
    }
}
