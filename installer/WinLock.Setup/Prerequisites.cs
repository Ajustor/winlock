using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinLock.Setup;

internal static class Prerequisites
{
    public const string DotNetPage = "https://dotnet.microsoft.com/download/dotnet/10.0";
    private const int FirstBuild = 22621;
    private static readonly string[] Frameworks = ["Microsoft.WindowsDesktop.App", "Microsoft.NETCore.App"];

    public static void CheckWindows() => CheckWindows(ReadWindowsBuild());

    public static void CheckWindows(int build)
    {
        if (build < FirstBuild)
        {
            throw new RefusalException(
                ExitCode.WindowsTooOld,
                "WinLock demande Windows 11, version 22H2 ou plus récente",
                $"Ce PC a une version plus ancienne (build {build}). Mettez Windows à jour, puis relancez l'installation.",
                canRetry: false);
        }
    }

    public static void CheckDotNet()
    {
        if (!HasDesktopRuntime(FindDotNetRoot()))
        {
            throw new RefusalException(
                ExitCode.DotNetMissing,
                "Il manque .NET 10 pour Windows",
                "WinLock a besoin du « .NET Desktop Runtime 10 », version x64. Il est gratuit et publié par Microsoft.\n\n" +
                $"Installez-le depuis cette page, puis choisissez « Réessayer » :\n{DotNetPage}",
                link: DotNetPage);
        }
    }

    /// <summary>
    /// Same folders as the .NET host: a release of 10.0, whatever its patch. The desktop runtime needs the base one.
    /// </summary>
    public static bool HasDesktopRuntime(string dotNetRoot) =>
        Frameworks.All(name =>
        {
            var folder = Path.Combine(dotNetRoot, "shared", name);
            return Directory.Exists(folder) && Directory.EnumerateDirectories(folder).Any(version =>
                Regex.IsMatch(Path.GetFileName(version), @"\A10\.0\.[0-9]+\z")
                && File.Exists(Path.Combine(version, $"{name}.deps.json")));
        });

    // Documented for every architecture in the 32-bit view of the registry.
    private static string FindDotNetRoot()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var key = machine.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
        return key?.GetValue("InstallLocation") as string ?? Path.Combine(Layout.ProgramFiles, "dotnet");
    }

    // Environment.OSVersion lies to a program whose manifest does not name this version of Windows.
    private static int ReadWindowsBuild()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return int.Parse((string)key!.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture);
    }
}
