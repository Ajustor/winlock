using System.Diagnostics;
using Xunit;

namespace WinLock.App.Tests;

/// <summary>Logic of the installer, in a temporary folder: nothing is installed, elevated or scheduled.</summary>
public class InstallerTests
{
    [Fact]
    public async Task CheckScriptPassesInWindowsPowerShell()
    {
        var start = new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", FindScript() })
        {
            start.ArgumentList.Add(argument);
        }

        // Tests started from PowerShell 7 inherit the path of its modules, which Windows PowerShell cannot load.
        start.Environment.Remove("PSModulePath");

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(process.ExitCode == 0, $"{await output}{await errors}");
    }

    private static string FindScript()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinLock.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "tools", "installer-check.ps1");
    }
}
