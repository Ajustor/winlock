using System;

namespace WinLock.Setup;

/// <summary>Exit codes, found in the log of Windows Installer: "CustomAction … returned actual error code N".</summary>
internal enum ExitCode
{
    Success = 0,
    InvalidArguments = 2,
    WindowsTooOld = 10,
    DotNetMissing = 11,
    NotAdministrator = 12,
    WrongAccount = 13,
    ZipInstallation = 14,
    UnknownFolder = 15,
    UnprotectedFolder = 16,
    ForeignTask = 17,
    StillRunning = 18,
    FileInUse = 19,
    NotElevated = 20,
    IncompleteFolder = 21,
}

/// <summary>The installation cannot go on. The texts are shown to the user, in French.</summary>
internal sealed class RefusalException(ExitCode code, string title, string details, bool canRetry = true, string? link = null)
    : Exception(title)
{
    public ExitCode Code { get; } = code;
    public string Details { get; } = details;

    /// <summary>The user can correct it without leaving the installation.</summary>
    public bool CanRetry { get; } = canRetry;

    /// <summary>Page to offer.</summary>
    public string? Link { get; } = link;
}
