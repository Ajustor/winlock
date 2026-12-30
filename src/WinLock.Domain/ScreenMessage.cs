using System.Globalization;
using System.Text;

namespace WinLock.Domain;

/// <summary>Message of the lock screen. Its limits keep the emergency line on the screen, whatever is typed.</summary>
public static class ScreenMessage
{
    /// <summary>UTF-16 units, as a text box counts them. A line break is one unit.</summary>
    public const int MaxLength = 120;

    public const int MaxLines = 4;

    /// <summary>
    /// Keeps what can be displayed, within the limits: lines separated by \n, no invalid surrogate, no
    /// control or direction character, no character cut in half. Cleaning twice changes nothing more.
    /// </summary>
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kept = new StringBuilder();
        var lines = 1;
        foreach (var rune in text.ReplaceLineEndings("\n").Trim().EnumerateRunes())
        {
            if (rune.Value == '\n')
            {
                // Beyond the last line, the text goes on after a space.
                kept.Append(lines < MaxLines ? '\n' : ' ');
                lines++;
            }
            else if (rune.Value == '\t')
            {
                kept.Append(' ');
            }
            else if (rune != Rune.ReplacementChar && Rune.GetUnicodeCategory(rune) != UnicodeCategory.Control && !IsDirection(rune))
            {
                kept.Append(rune.ToString());
            }
        }

        return Shorten(kept.ToString()).Trim();
    }

    // Embeddings, overrides and isolates. The joiners stay: many emoji need them.
    private static bool IsDirection(Rune rune) => rune.Value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);

    private static string Shorten(string text)
    {
        if (text.Length <= MaxLength)
        {
            return text;
        }

        var end = 0;
        while (end + StringInfo.GetNextTextElementLength(text, end) is var next && next <= MaxLength)
        {
            end = next;
        }

        return text[..end];
    }
}
