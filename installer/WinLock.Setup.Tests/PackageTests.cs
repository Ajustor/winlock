using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace WinLock.Setup.Tests;

/// <summary>Rules of the package that WiX cannot check, read in its source. Nothing is installed.</summary>
public class PackageTests
{
    private static readonly string Root = FindRoot();
    private static readonly XDocument Package = XDocument.Load(Path.Combine(Root, "installer", "WinLock.Msi", "Package.wxs"));

    [Fact]
    public void EveryElevatedActionIsKnown()
    {
        string[] elevated = ["guard-install", "guard-removal", "register-task", "remove-task", "restore-task", "restore-task", "forget-task"];

        var commands = Actions().Where(action => (string?)action.Attribute("Impersonate") == "no")
            .Select(action => action.Attribute("ExeCommand")!.Value.Split(' ')[0]);

        Assert.Equal(elevated.OrderBy(name => name), commands.OrderBy(name => name));
    }

    /// <summary>The names all in capitals can be set by the command line of msiexec.</summary>
    [Fact]
    public void ElevatedActionsReceiveOnlyTheUserOfWindowsInstaller()
    {
        var arguments = Actions().Where(action => (string?)action.Attribute("Impersonate") == "no")
            .SelectMany(action => action.Attribute("ExeCommand")!.Value.Split(' ').Skip(1)).Distinct();

        Assert.Equal(["[UserSID]"], arguments);
    }

    /// <summary>Under the black screen, WinLock ending would open the session.</summary>
    [Fact]
    public void NothingStopsAProgramOrThePc()
    {
        string[] forbidden = ["CloseApplication", "ScheduleReboot", "ForceReboot", "ServiceControl", "RestartResource"];
        Assert.DoesNotContain(Package.Descendants(), element => forbidden.Contains(element.Name.LocalName));

        var sources = Directory.EnumerateFiles(Path.Combine(Root, "installer", "WinLock.Setup"), "*.cs").Select(File.ReadAllText).ToList();
        Assert.NotEmpty(sources);
        Assert.DoesNotContain(sources, text => text.Contains(".Kill(") || text.Contains("CloseMainWindow") || text.Contains(".Stop("));
    }

    [Fact]
    public void VersionsOfThePackageFollowTheReleases()
    {
        var start = new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(Root, "tools", "msi-version.ps1")}\" -SelfCheck")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };

        // Tests started from PowerShell 7 inherit the path of its modules, which Windows PowerShell cannot load.
        start.EnvironmentVariables.Remove("PSModulePath");

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output);
        Assert.Contains("self-check passed", output);
    }

    private static XElement[] Actions() => [.. Package.Descendants().Where(element => element.Name.LocalName == "CustomAction")];

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinLock.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("WinLock.slnx not found.");
    }
}
