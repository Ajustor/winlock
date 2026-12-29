using System;
using Xunit;

namespace WinLock.Setup.Tests;

internal static class Refusals
{
    public static void Expect(ExitCode code, Action action) => Assert.Equal(code, Assert.Throws<RefusalException>(action).Code);
}
