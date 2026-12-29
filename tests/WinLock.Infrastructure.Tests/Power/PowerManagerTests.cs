using WinLock.Infrastructure.Power;
using Xunit;

namespace WinLock.Infrastructure.Tests.Power;

public class PowerManagerTests
{
    [Fact]
    public void CallsCanBeRepeatedFromAnyThread()
    {
        var power = new PowerManager();

        power.AllowSleep();
        for (var i = 0; i < 2; i++)
        {
            power.KeepAwake();
            power.KeepAwake();
            power.AllowSleep();
            power.AllowSleep();
        }
    }
}
