using System.Globalization;
using System.Text;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;

namespace WinLock.App.Pairing;

/// <summary>Texts of the pairing window.</summary>
internal static class PairingText
{
    public const string Title = "WinLock : associer un téléphone";

    public const string Waiting = "Sur votre téléphone, ouvrez WinLock et choisissez « Associer ce PC ».";

    public const string Question = "Ce code est-il identique sur votre téléphone ?";

    public const string CodeName = "Code à comparer avec celui du téléphone";

    public const string Accept = "Oui, associer";

    public const string Refuse = "Non";

    public const string Cancel = "Annuler";

    public const string Close = "Fermer";

    public const string Interrupted =
        "La connexion avec le téléphone a été interrompue. Recommencez sur le téléphone.";

    private const string TryAgain =
        $"Pour recommencer, choisissez « {Dialogs.PairMenuEntry} » dans le menu de l'icône WinLock.";

    private const int MaxNameLength = 32;

    /// <summary>« 123 456 ».</summary>
    public static string Code(string code) => $"{code[..3]} {code[3..]}";

    public static string Phone(string untrustedName) => $"Téléphone : {PhoneName(untrustedName)}";

    /// <summary>Said before anything is replaced.</summary>
    public static string Replaced(string untrustedName) =>
        $"Le téléphone « {PhoneName(untrustedName)} » est déjà associé. Il sera remplacé.";

    public static string Remaining(TimeSpan remaining)
    {
        var seconds = (int)Math.Ceiling(remaining.TotalSeconds);
        return seconds >= 60
            ? $"Temps restant : {seconds / 60} min {seconds % 60} s"
            : $"Temps restant : {seconds} s";
    }

    /// <summary>What prevents the phone from connecting, or null.</summary>
    public static string? Problem(PhoneTransportState state) => state switch
    {
        PhoneTransportState.Listening => null,
        PhoneTransportState.BluetoothOff =>
            "Le Bluetooth de ce PC est désactivé. Activez-le dans Paramètres > Bluetooth et appareils.",
        PhoneTransportState.NoAdapter =>
            "Bluetooth introuvable sur ce PC. Activez-le dans Paramètres > Bluetooth et appareils, "
            + "ou branchez un adaptateur Bluetooth.",
        _ => "Le Bluetooth n'est pas encore prêt. Si ce message reste affiché, désactivez puis réactivez le "
            + "Bluetooth dans Paramètres > Bluetooth et appareils.",
    };

    /// <summary>What happened, then what to do next.</summary>
    public static string End(PairingOutcome outcome) => outcome switch
    {
        PairingOutcome.Paired =>
            "Téléphone associé.\n\n"
            + "Pour déverrouiller ce PC, ouvrez WinLock sur le téléphone, appuyez sur « Déverrouiller », "
            + "puis posez votre doigt.\n\n"
            + "Si le téléphone affiche une erreur, recommencez l'association.",
        PairingOutcome.Rejected => $"Association refusée. Rien n'a été modifié.\n\n{TryAgain}",
        PairingOutcome.WindowClosed => $"Temps écoulé. Rien n'a été modifié.\n\n{TryAgain}",
        _ => "L'association n'a pas pu être enregistrée.\n\n"
            + $"{TryAgain} Si l'erreur persiste, quittez WinLock puis relancez-le.",
    };

    /// <summary>
    /// The phone chooses its name: keeps one short line of visible characters. Without this, it could
    /// reverse the reading direction or push the question out of the window.
    /// </summary>
    public static string PhoneName(string untrustedName)
    {
        // Invalid surrogates first, which Normalize refuses; then accents, so that no real letter is lost.
        var valid = string.Concat(untrustedName.EnumerateRunes().Select(rune => rune.ToString()));
        var visible = new StringBuilder();
        foreach (var rune in valid.Normalize().EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsWhiteSpace(rune) || category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                visible.Append(' ');
            }
            else if (rune != Rune.ReplacementChar
                && category is not (UnicodeCategory.Control
                    or UnicodeCategory.Format
                    or UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.EnclosingMark
                    or UnicodeCategory.PrivateUse
                    or UnicodeCategory.OtherNotAssigned))
            {
                visible.Append(rune.ToString());
            }
        }

        var name = string.Join(' ', visible.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length == 0)
        {
            return "sans nom";
        }

        var text = new StringInfo(name);
        return text.LengthInTextElements <= MaxNameLength
            ? name
            : text.SubstringByTextElements(0, MaxNameLength - 1).TrimEnd() + "…";
    }
}
