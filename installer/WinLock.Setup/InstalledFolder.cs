using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace WinLock.Setup;

/// <summary>
/// Program Files\WinLock. WinLock starts elevated without asking: a program able to change this folder would get its rights.
/// Windows Installer keeps the rights of a folder that already exists, hence these checks before and after the copy.
/// </summary>
internal static class InstalledFolder
{
    // Write, append, extended attributes, delete a child, attributes, delete, permissions, ownership, and the
    // generic rights that imply them.
    private const int WriteRights = 0x2 | 0x4 | 0x10 | 0x40 | 0x100 | 0x10000 | 0x40000 | 0x80000 | 0x10000000 | 0x40000000;

    private static readonly HashSet<string> Trusted =
    [
        "S-1-5-18", // System
        "S-1-5-32-544", // Administrators
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", // TrustedInstaller
    ];

    /// <summary>What was there before the first installation. Unelevated: meant to explain, not to protect.</summary>
    public static void CheckExisting(string folder, bool isUpgrade)
    {
        CheckZipInstallation(folder);
        if (!isUpgrade && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new RefusalException(
                ExitCode.UnknownFolder,
                "Le dossier de WinLock existe déjà",
                $"Il n'a pas été créé par cette installation : {folder}\n\n" +
                "Vérifiez son contenu, supprimez-le, puis choisissez « Réessayer ».");
        }
    }

    public static void CheckZipInstallation(string folder)
    {
        if (File.Exists(Path.Combine(folder, Layout.ZipManifestName)))
        {
            throw new RefusalException(
                ExitCode.ZipInstallation,
                "Désinstallez d'abord l'ancienne version de WinLock",
                $"1. Ouvrez le dossier {folder}\n" +
                "2. Double-cliquez sur Desinstaller.cmd.\n" +
                "3. Répondez non quand il propose de supprimer l'association du téléphone : elle sera conservée.\n\n" +
                "Choisissez ensuite « Réessayer ».");
        }
    }

    /// <summary>Program Files itself, then the folder of WinLock with all that it contains, if it exists.</summary>
    public static void CheckProtection(string programFiles, string folder)
    {
        CheckItem(new DirectoryInfo(programFiles));
        if (Directory.Exists(folder))
        {
            CheckTree(new DirectoryInfo(folder));
        }
    }

    // A link is refused before it is followed.
    private static void CheckTree(DirectoryInfo folder)
    {
        CheckItem(folder);
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (item is DirectoryInfo child)
            {
                CheckTree(child);
            }
            else
            {
                CheckItem(item);
            }
        }
    }

    private static void CheckItem(FileSystemInfo item)
    {
        const AccessControlSections Sections = AccessControlSections.Owner | AccessControlSections.Access;
        FileSystemSecurity security = item is DirectoryInfo
            ? new DirectorySecurity(item.FullName, Sections)
            : new FileSecurity(item.FullName, Sections);
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0 || !IsProtected(security))
        {
            throw new RefusalException(
                ExitCode.UnprotectedFolder,
                "Le dossier de WinLock n'est pas assez protégé",
                $"Un utilisateur ordinaire peut modifier cet emplacement : {item.FullName}\n\n" +
                "WinLock démarre avec les droits d'administrateur : un autre programme pourrait en profiter. " +
                "Si c'est le dossier de WinLock, vérifiez son contenu, supprimez-le, puis choisissez « Réessayer ».");
        }
    }

    /// <summary>False if anyone but the system and the administrators owns the item or can modify it.</summary>
    public static bool IsProtected(FileSystemSecurity security)
    {
        if (security.GetOwner(typeof(SecurityIdentifier)) is not { } owner || !Trusted.Contains(owner.Value))
        {
            return false;
        }

        // Inherit-only entries do not apply to the item itself: they are seen again on its children.
        return !security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(rule =>
            (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0
            && rule.AccessControlType == AccessControlType.Allow
            && ((int)rule.FileSystemRights & WriteRights) != 0
            && !Trusted.Contains(rule.IdentityReference.Value));
    }

    /// <summary>The task must not be registered for a program that is not there.</summary>
    public static void CheckComplete(string appPath)
    {
        if (!File.Exists(appPath))
        {
            throw new RefusalException(ExitCode.IncompleteFolder, "WinLock n'a pas été copié", appPath);
        }
    }

    /// <summary>A running program, and the libraries it uses, cannot be opened for writing.</summary>
    public static void CheckUnused(string folder, int attempts = 10)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var programs = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).ToUpperInvariant() is ".EXE" or ".DLL");
        foreach (var path in programs)
        {
            for (var attempt = 1; !CanOpen(path); attempt++)
            {
                // An antivirus may be reading the file for a moment.
                if (attempt >= attempts)
                {
                    throw new RefusalException(ExitCode.FileInUse, "Un fichier de WinLock est utilisé", path);
                }

                Thread.Sleep(300);
            }
        }
    }

    private static bool CanOpen(string path)
    {
        try
        {
            using var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
