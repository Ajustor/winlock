using WinLock.Infrastructure.Logging;

namespace WinLock.App;

/// <summary>Every message shown outside the black screen.</summary>
internal static class Dialogs
{
    public const string PairMenuEntry = "Associer un téléphone";

    public const string PresenceMenuEntry = "Verrouiller si le téléphone s'éloigne";

    public const string LockScreenMenuEntry = "Écran de verrouillage…";

    private const string Title = "WinLock";

    public static string TrayTooltip(bool isPhonePaired) =>
        isPhonePaired ? "WinLock : téléphone associé" : "WinLock : aucun téléphone associé";

    public static void ShowInvalidArguments(string error) => Show(error, MessageBoxIcon.Error);

    public static void ShowAlreadyRunning() => Show(
        "WinLock est déjà lancé. Utilisez son icône dans la zone de notification.", MessageBoxIcon.Information);

    public static void ShowStartFailure() => Show(
        $"WinLock n'a pas pu démarrer.\n\nDétails dans le journal :\n{FileLog.DefaultDirectory}", MessageBoxIcon.Error);

    public static void ShowUnexpectedError() => Show(
        "Une erreur inattendue s'est produite. Quittez WinLock puis relancez-le.\n\n"
        + $"Détails dans le journal :\n{FileLog.DefaultDirectory}",
        MessageBoxIcon.Error);

    public static void ShowShortcutUnavailable() => Show(
        "Le raccourci Ctrl+Alt+Maj+L est déjà utilisé par un autre programme.\n\n"
        + "Pour verrouiller, utilisez l'icône de WinLock dans la zone de notification.",
        MessageBoxIcon.Warning);

    public static void ShowGuardianUnavailable() => Show(
        "Le gardien de WinLock n'a pas pu démarrer. Il verrouille Windows si WinLock s'arrête pendant le verrouillage.\n\n"
        + "Sans lui, « Verrouiller » passe directement au verrou Windows : il faudra saisir votre PIN. "
        + "WinLock réessaie automatiquement.\n\n"
        + $"Détails dans le journal :\n{FileLog.DefaultDirectory}",
        MessageBoxIcon.Warning);

    public static void ShowSettingNotSaved() => Show(
        "Le réglage n'a pas pu être enregistré. Rien n'a été modifié.\n\n"
        + "Réessayez. Si l'erreur persiste, quittez WinLock puis relancez-le.",
        MessageBoxIcon.Warning);

    /// <param name="owner">So that a lock can close it.</param>
    public static void ShowLockScreenNotSaved(IWin32Window owner) => Show(
        "L'écran de verrouillage n'a pas pu être enregistré. Rien n'a été modifié.\n\n"
        + $"Réessayez. Si l'erreur persiste, consultez le journal :\n{FileLog.DefaultDirectory}",
        MessageBoxIcon.Warning,
        owner);

    /// <param name="owner">So that a lock can close it.</param>
    /// <param name="problem">What is wrong, then what to do.</param>
    public static void ShowPictureProblem(IWin32Window owner, string problem) => Show(problem, MessageBoxIcon.Warning, owner);

    /// <summary>Locking without a phone is allowed: only the Windows PIN will unlock.</summary>
    public static bool ConfirmLockWithoutPhone() => Ask(
        "Aucun téléphone n'est associé.\n\n"
        + $"Pour en associer un, choisissez « {PairMenuEntry} » dans le menu de l'icône WinLock.\n\n"
        + "Sans téléphone, il faudra faire Ctrl+Alt+Suppr, puis saisir votre PIN Windows pour déverrouiller.\n\n"
        + "Verrouiller quand même ?",
        MessageBoxDefaultButton.Button1);

    public static bool ConfirmStartOver(string path) => Ask(
        $"La configuration de WinLock est illisible :\n{path}\n\n"
        + "Voulez-vous repartir de zéro ? Il faudra associer de nouveau votre téléphone. "
        + "Le fichier actuel sera conservé à côté, avec la date et l'extension .bak.\n\n"
        + "Si vous répondez Non, WinLock se ferme sans rien modifier.",
        MessageBoxDefaultButton.Button2);

    public static void ShowStartOverFailure(string path) => Show(
        "La configuration n'a pas pu être remplacée. Vérifiez qu'aucun programme n'utilise ce fichier, "
        + $"puis relancez WinLock :\n{path}",
        MessageBoxIcon.Error);

    private static void Show(string text, MessageBoxIcon icon, IWin32Window? owner = null) =>
        MessageBox.Show(owner, text, Title, MessageBoxButtons.OK, icon);

    private static bool Ask(string text, MessageBoxDefaultButton defaultButton) =>
        MessageBox.Show(text, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, defaultButton) == DialogResult.Yes;
}
