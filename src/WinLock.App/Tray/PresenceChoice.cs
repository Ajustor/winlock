using WinLock.Application.Ports;

namespace WinLock.App.Tray;

/// <summary>State of the menu entry « Verrouiller si le téléphone s'éloigne ».</summary>
/// <param name="IsAvailable">Whether the user can change it.</param>
/// <param name="IsChecked">Whether it is in effect: never while it is not available.</param>
/// <param name="Explanation">Why it is not available, or null.</param>
internal sealed record PresenceChoice(bool IsAvailable, bool IsChecked, string? Explanation)
{
    /// <param name="state">Null if the configuration is unreadable.</param>
    public static PresenceChoice From(PairingState? state) => state switch
    {
        null => Unavailable("Configuration illisible. Quittez WinLock puis relancez-le."),
        { Phone: null } => Unavailable("Aucun téléphone n'est associé."),
        { Phone.Address: null } => Unavailable("Déverrouillez une fois avec le téléphone pour l'activer."),
        _ => new PresenceChoice(true, state.LocksWhenPhoneLeaves, null),
    };

    private static PresenceChoice Unavailable(string explanation) => new(false, false, explanation);
}
