using System;
using System.IO;

namespace WinLock.Setup;

/// <summary>Places fixed by Windows and by the package, never received from the caller.</summary>
internal static class Layout
{
    public const string AppFileName = "WinLock.App.exe";

    /// <summary>List of files written by the installer of the ZIP archives.</summary>
    public const string ZipManifestName = "WinLock.files.sha256";

    public static string ProgramFiles { get; } = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public static string Folder { get; } = Path.Combine(ProgramFiles, "WinLock");
    public static string AppPath { get; } = Path.Combine(Folder, AppFileName);
}
