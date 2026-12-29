using WinLock.Infrastructure.Session;
using Xunit;

namespace WinLock.Infrastructure.Tests.Session;

/// <summary>Read-only queries: the answer depends on the machine, but they must never throw.</summary>
public class SessionQueriesTests
{
    [Fact]
    public void TheInputDesktopIsAlwaysDescribed() => Assert.NotEmpty(InputDesktop.Describe());

    [Fact]
    public void TheLockQueryNeverThrows() => Assert.Null(Record.Exception(() => WindowsLock.IsSessionLocked()));
}
