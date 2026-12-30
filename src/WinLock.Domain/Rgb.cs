using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace WinLock.Domain;

/// <summary>Opaque sRGB colour, and the contrast defined by WCAG 2.</summary>
public readonly record struct Rgb(byte Red, byte Green, byte Blue)
{
    /// <summary>Smallest contrast at which an ordinary text is considered readable.</summary>
    public const double MinimumContrast = 4.5;

    public static Rgb Black => default;

    public static Rgb White => new(0xFF, 0xFF, 0xFF);

    /// <summary>From 0, black, to 1, white.</summary>
    public double Luminance => (0.2126 * Linear(Red)) + (0.7152 * Linear(Green)) + (0.0722 * Linear(Blue));

    /// <summary>Share of one channel in <see cref="Luminance"/>, before its weight.</summary>
    public static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>Between two luminances: from 1 to 21.</summary>
    public static double Contrast(double one, double other) =>
        (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);

    public bool IsReadableOn(Rgb background) => Contrast(Luminance, background.Luminance) >= MinimumContrast;

    /// <summary>Only the form written by <see cref="ToString"/>, in either case.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out Rgb color)
    {
        color = default;
        if (text is not { Length: 7 }
            || text[0] != '#'
            || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        color = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    /// <summary>« #RRGGBB ».</summary>
    public override string ToString() => $"#{Red:X2}{Green:X2}{Blue:X2}";
}
