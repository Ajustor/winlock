using System.Globalization;
using WinLock.Domain;

namespace WinLock.App.Overlay;

internal enum OverlayLineKind
{
    Time,
    Date,
    Message,

    /// <summary>Cannot be removed nor made unreadable by the choices of the user.</summary>
    Notice,
}

internal readonly record struct OverlayLine(OverlayLineKind Kind, string Text);

/// <summary>Content of the lock screen, on the primary monitor.</summary>
internal static class OverlayText
{
    public const string FontName = "Segoe UI";

    public const string TimeFontName = "Segoe UI Light";

    /// <summary>Drawn in the colour of the text.</summary>
    public const string EmojiFontName = "Segoe UI Emoji";

    /// <summary>Largest value of <see cref="Shift"/>, in either direction.</summary>
    public const int MaxShift = 8;

    private const string Emergency = "Secours : Ctrl+Alt+Suppr, puis votre PIN Windows.";

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <param name="settings">Choices of the user.</param>
    /// <param name="now">Local time.</param>
    /// <param name="releaseIn">Seconds before the automatic release of a debug build.</param>
    public static List<OverlayLine> Create(LockScreenSettings settings, DateTime now, int? releaseIn)
    {
        var lines = new List<OverlayLine>();
        if (settings.ShowsTime)
        {
            lines.Add(new(OverlayLineKind.Time, now.ToString("HH:mm", CultureInfo.InvariantCulture)));
        }

        if (settings.ShowsDate)
        {
            lines.Add(new(OverlayLineKind.Date, now.ToString("dddd d MMMM", French)));
        }

        lines.Add(new(OverlayLineKind.Message, settings.Message.Length > 0 ? settings.Message : "Verrouillé."));
        lines.Add(new(OverlayLineKind.Notice, Emergency));
        if (releaseIn is { } seconds)
        {
            lines.Add(new(OverlayLineKind.Notice, $"Développement : libération automatique dans {seconds} s."));
        }

        return lines;
    }

    /// <summary>Offset of the text at 100 % scale, different every minute, against burn-in.</summary>
    public static int Shift(DateTime now) => (now.Minute % 5 * 4) - MaxShift;
}
