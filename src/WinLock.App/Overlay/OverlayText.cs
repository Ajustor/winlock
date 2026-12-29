using System.Globalization;

namespace WinLock.App.Overlay;

internal readonly record struct OverlayLine(string Text, float Points);

/// <summary>Content of the black screen, on the primary monitor.</summary>
internal static class OverlayText
{
    public const string FontName = "Segoe UI";

    public static readonly Color Color = Color.FromArgb(0x5A, 0x5A, 0x5A);

    /// <param name="now">Local time.</param>
    /// <param name="releaseIn">Seconds before the automatic release of a debug build.</param>
    public static OverlayLine[] Create(DateTime now, int? releaseIn)
    {
        OverlayLine[] lines =
        [
            new(now.ToString("HH:mm", CultureInfo.InvariantCulture), 48),
            new("Verrouillé. Déverrouillez avec votre téléphone.", 14),
            new("Secours : Ctrl+Alt+Suppr, puis votre PIN Windows.", 11),
        ];
        return releaseIn is { } seconds
            ? [.. lines, new($"Développement : libération automatique dans {seconds} s.", 11)]
            : lines;
    }

    /// <summary>Offset of the text at 100 % scale, different every minute, against burn-in.</summary>
    public static int Shift(DateTime now) => (now.Minute % 5 * 4) - 8;
}
