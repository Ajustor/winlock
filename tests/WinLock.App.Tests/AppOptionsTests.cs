using WinLock.App.Startup;
using Xunit;

namespace WinLock.App.Tests;

/// <summary>The parser alone, in both builds: no test launches the application.</summary>
public class AppOptionsTests
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("60", 60)]
    [InlineData("120", 120)]
    public void DebugBuildAcceptsADelayWithinBounds(string value, int expected)
    {
        Assert.True(AppOptions.TryParse(["--dev-release-after", value], isDebugBuild: true, out var options, out var error));

        Assert.Equal(expected, options.ReleaseAfterSeconds);
        Assert.Null(error);
    }

    [Theory]
    [InlineData()]
    [InlineData("--dev-release-after")]
    [InlineData("--dev-release-after", "")]
    [InlineData("--dev-release-after", "0")]
    [InlineData("--dev-release-after", "-1")]
    [InlineData("--dev-release-after", "+5")]
    [InlineData("--dev-release-after", " 5")]
    [InlineData("--dev-release-after", "5.0")]
    [InlineData("--dev-release-after", "121")]
    [InlineData("--dev-release-after", "99999999999")]
    [InlineData("--dev-release-after", "abc")]
    [InlineData("--dev-release-after", "10", "--dev-release-after", "20")]
    [InlineData("--dev-release-after", "10", "extra")]
    [InlineData("--dev-release-after=10")]
    [InlineData("--DEV-RELEASE-AFTER", "10")]
    [InlineData("10", "--dev-release-after")]
    [InlineData("--other")]
    public void DebugBuildRefusesEverythingElse(params string[] args) => AssertRefused(args, isDebugBuild: true);

    [Fact]
    public void ReleaseBuildAcceptsNoArgument()
    {
        Assert.True(AppOptions.TryParse([], isDebugBuild: false, out var options, out _));

        Assert.Null(options.ReleaseAfterSeconds);
    }

    [Theory]
    [InlineData("--dev-release-after", "10")]
    [InlineData("--dev-release-after")]
    [InlineData("--other", "--dev-release-after", "10")]
    [InlineData("--other")]
    [InlineData("")]
    public void ReleaseBuildRefusesEveryArgument(params string[] args) => AssertRefused(args, isDebugBuild: false);

    [Fact]
    public void BuildKindMatchesTheConfiguration()
    {
#if DEBUG
        Assert.True(AppOptions.IsDebugBuild);
#else
        Assert.False(AppOptions.IsDebugBuild);
#endif
    }

    private static void AssertRefused(string[] args, bool isDebugBuild)
    {
        Assert.False(AppOptions.TryParse(args, isDebugBuild, out var options, out var error));
        Assert.Null(options);
        Assert.NotEmpty(error);
    }
}
