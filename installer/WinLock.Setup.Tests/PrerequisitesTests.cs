using System;
using Xunit;

namespace WinLock.Setup.Tests;

public sealed class PrerequisitesTests : IDisposable
{
    private readonly TemporaryFolder _dotNet = new();

    public void Dispose() => _dotNet.Dispose();

    [Fact]
    public void NeedsWindows11Version22H2()
    {
        Prerequisites.CheckWindows(22621);
        Refusals.Expect(ExitCode.WindowsTooOld, () => Prerequisites.CheckWindows(22000));
    }

    [Theory]
    [InlineData("10.0.0")]
    [InlineData("10.0.11")]
    public void AcceptsAnyPatch(string version)
    {
        AddFrameworks(version, version);
        Assert.True(Prerequisites.HasDesktopRuntime(_dotNet.Root));
    }

    [Theory]
    [InlineData("9.0.14")]
    [InlineData("10.0.0-rc.1.25451.107")]
    [InlineData("10.1.0")]
    [InlineData("100.0.1")]
    [InlineData("11.0.0")]
    public void RefusesAnotherVersion(string version)
    {
        AddFrameworks(version, "10.0.1");
        Assert.False(Prerequisites.HasDesktopRuntime(_dotNet.Root));
    }

    [Fact]
    public void RefusesAMissingOrIncompleteRuntime()
    {
        Assert.False(Prerequisites.HasDesktopRuntime(_dotNet.Path("missing")));

        // The base runtime alone, as installed for command line programs.
        AddFramework("Microsoft.NETCore.App", "10.0.1");
        Assert.False(Prerequisites.HasDesktopRuntime(_dotNet.Root));

        // A folder left by an uninstallation.
        _dotNet.Write(@"shared\Microsoft.WindowsDesktop.App\10.0.1\left.txt");
        Assert.False(Prerequisites.HasDesktopRuntime(_dotNet.Root));
    }

    private void AddFrameworks(string desktop, string core)
    {
        AddFramework("Microsoft.WindowsDesktop.App", desktop);
        AddFramework("Microsoft.NETCore.App", core);
    }

    private void AddFramework(string name, string version) => _dotNet.Write($@"shared\{name}\{version}\{name}.deps.json");
}
