using System.Collections.Generic;
using Xunit;

namespace WinLock.Setup.Tests;

public class RunningWinLockTests
{
    [Fact]
    public void LooksForBothPrograms()
    {
        var names = new List<string>();
        RunningWinLock.Check(name =>
        {
            names.Add(name);
            return 0;
        });
        Assert.Equal(["WinLock.App", "WinLock.Guardian"], names);
    }

    [Theory]
    [InlineData("WinLock.App")]
    [InlineData("WinLock.Guardian")]
    public void RefusesAsLongAsOneRuns(string running) =>
        Refusals.Expect(ExitCode.StillRunning, () => RunningWinLock.Check(name => name == running ? 1 : 0));
}
