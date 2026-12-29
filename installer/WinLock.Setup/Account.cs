using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace WinLock.Setup;

/// <summary>The scheduled task is for the user of the desktop, never for the account typed in the UAC prompt.</summary>
internal static class Account
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>Unelevated check of the account that runs the installation.</summary>
    public static void Check(string installerSid)
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();

        // Session 0 has no desktop: whoever has a session open is then accepted.
        var ownSession = process.SessionId == 0 ? null : Sessions.FindUser(process.SessionId);
        string[] users = ownSession is null ? [.. Sessions.FindUsers()] : [ownSession];

        // An unelevated administrator has the group for refusals only: it is a claim, not a role.
        var isAdministrator = identity.Claims.Any(claim => claim.Value == Administrators.Value);
        Check(installerSid, identity.User!.Value, users, isAdministrator);
    }

    public static void Check(string installerSid, string currentSid, IEnumerable<string> sessionUsers, bool isAdministrator)
    {
        if (installerSid != currentSid || !IsUser(currentSid) || !sessionUsers.Contains(currentSid))
        {
            throw WrongAccount();
        }

        if (!isAdministrator)
        {
            throw new RefusalException(
                ExitCode.NotAdministrator,
                "Votre compte Windows n'est pas administrateur",
                "WinLock tourne avec les droits d'administrateur. Il ne pourrait pas démarrer dans votre session, même si " +
                "un administrateur l'installait pour vous.",
                canRetry: false);
        }
    }

    /// <summary>Elevated check: what Windows Installer gives is only accepted if this user has a session open.</summary>
    public static void Validate(string sid) => Validate(sid, Sessions.FindUsers());

    public static void Validate(string sid, IEnumerable<string> sessionUsers)
    {
        if (!IsUser(sid) || !sessionUsers.Contains(sid))
        {
            throw WrongAccount();
        }
    }

    /// <summary>A person: local or domain account, or Microsoft Entra account. Not a service nor a group of Windows.</summary>
    public static bool IsUser(string sid) =>
        Regex.IsMatch(sid, @"\AS-1-(5-21|12-1)(-(0|[1-9][0-9]{0,9})){4}\z");

    public static void RequireElevation()
    {
        if (!IsElevated())
        {
            throw new RefusalException(ExitCode.NotElevated, "Droits d'administrateur absents", "", canRetry: false);
        }
    }

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static RefusalException WrongAccount() => new(
        ExitCode.WrongAccount,
        "Relancez l'installation par un double-clic",
        "Elle a été lancée avec un autre compte que celui de votre session : WinLock démarrerait pour ce compte, pas pour vous.\n\n" +
        "Double-cliquez sur le fichier sans « Exécuter en tant qu'administrateur » : Windows demandera lui-même les droits.",
        canRetry: false);
}
