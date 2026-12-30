using System.Drawing.Text;
using System.Globalization;
using WinLock.Domain;

namespace WinLock.App.Overlay;

/// <param name="Kind">Decides the colour.</param>
/// <param name="Text">A line, or a part of it in a single font.</param>
/// <param name="Box">Where it is, without the shift against burn-in.</param>
/// <param name="FontName">Family.</param>
/// <param name="FontSize">In pixels.</param>
internal readonly record struct PlacedLine(OverlayLineKind Kind, string Text, RectangleF Box, string FontName, float FontSize);

/// <summary>
/// Place of each line on a monitor. The sizes follow the monitor, in hundredths of its width. Whatever the
/// message and the monitor, everything stays on the screen, and the emergency line on a single line.
/// </summary>
internal static class OverlayLayout
{
    private const float Margin = 5;
    private const float Gap = 0.9f;
    private const float MessageWidth = 64;
    private const float NoticeSize = 1.35f;

    // Characters of 9 points, like the ordinary texts of Windows, whatever the monitor.
    private const float SmallestNotice = 12;

    /// <summary>How the texts are measured and drawn. The same at every size: the preview is a reduction.</summary>
    public const TextRenderingHint Rendering = TextRenderingHint.AntiAlias;

    /// <summary>For one line, never cut nor continued on the next one.</summary>
    public static StringFormat CreateFormat() => new(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces,
    };

    /// <param name="graphics">Only measures. Its scale does not matter.</param>
    /// <param name="settings">Choices of the user.</param>
    /// <param name="lines">In the order of the screen.</param>
    /// <param name="monitor">Physical pixels.</param>
    /// <param name="dpi">96 at 100 % scale.</param>
    public static List<PlacedLine> Place(
        Graphics graphics, LockScreenSettings settings, IReadOnlyList<OverlayLine> lines, Size monitor, uint dpi)
    {
        graphics.TextRenderingHint = Rendering;

        // By its width up to 16:9; a wider monitor would otherwise get texts too tall for it.
        var unit = Math.Min(monitor.Width, monitor.Height * 16 / 9f) / 100;
        unit = Math.Max(unit, SmallestNotice * dpi / 96 / NoticeSize);
        while (true)
        {
            var margin = Math.Max(Margin * unit, (OverlayText.MaxShift + 1) * dpi / 96f);
            var area = RectangleF.FromLTRB(margin, margin, monitor.Width - margin, monitor.Height - margin);
            var placed = Stack(graphics, settings, lines, area, unit);

            // Half a pixel for the roundings. Below a few pixels, the monitor itself is too small for a text.
            var limits = RectangleF.Inflate(area, 0.5f, 0.5f);
            if (unit < 1 || placed.TrueForAll(line => limits.Contains(line.Box)))
            {
                return placed;
            }

            unit *= 0.95f;
        }
    }

    private static List<PlacedLine> Stack(
        Graphics graphics, LockScreenSettings settings, IReadOnlyList<OverlayLine> lines, RectangleF area, float unit)
    {
        var column = (int)settings.Position % 3;
        var row = (int)settings.Position / 3;
        using var format = CreateFormat();
        var placed = new List<PlacedLine>();
        var y = 0f;
        foreach (var line in lines)
        {
            var (fontName, size, lineHeight) = Describe(line.Kind, settings.ClockSize);
            using var font = new Font(fontName, size * unit, GraphicsUnit.Pixel);
            using var emojiFont = new Font(OverlayText.EmojiFontName, size * unit, GraphicsUnit.Pixel);
            float Measure(string text) => Split(text).Sum(
                part => graphics.MeasureString(part.Text, part.IsEmoji ? emojiFont : font, PointF.Empty, format).Width);

            y += (placed.Count == 0 ? 0 : Gap * unit) + (line.Kind == OverlayLineKind.Message ? Gap * unit : 0);
            var texts = line.Kind == OverlayLineKind.Message
                ? line.Text.Split('\n').SelectMany(text => Wrap(text, Math.Min(MessageWidth * unit, area.Width), Measure))
                : [line.Text];
            foreach (var text in texts)
            {
                var x = area.X + ((area.Width - Measure(text)) * column / 2);
                foreach (var part in Split(text))
                {
                    var width = Measure(part.Text);
                    placed.Add(new PlacedLine(
                        line.Kind,
                        part.Text,
                        new RectangleF(x, y, width, size * lineHeight * unit),
                        part.IsEmoji ? OverlayText.EmojiFontName : fontName,
                        size * unit));
                    x += width;
                }

                y += size * lineHeight * unit;
            }
        }

        var top = area.Y + ((area.Height - y) * row / 2);
        return placed.ConvertAll(line => line with { Box = line.Box with { Y = line.Box.Y + top } });
    }

    private static (string FontName, float Size, float LineHeight) Describe(OverlayLineKind kind, ClockSize clock) => kind switch
    {
        OverlayLineKind.Time => (
            OverlayText.TimeFontName, clock switch { ClockSize.Small => 3.8f, ClockSize.Medium => 5.6f, _ => 10 }, 1),
        OverlayLineKind.Date => (OverlayText.FontName, 1.9f, 1.3f),
        OverlayLineKind.Message => (OverlayText.FontName, 1.8f, 1.4f),
        _ => (OverlayText.FontName, NoticeSize, 1.4f),
    };

    /// <summary>GDI+ draws a box for an emoji that the font does not have, instead of taking another font.</summary>
    private static List<(string Text, bool IsEmoji)> Split(string line)
    {
        var parts = new List<(string Text, bool IsEmoji)>();
        foreach (var character in Characters(line))
        {
            var isEmoji = character.EnumerateRunes().Any(rune => rune.Value is (>= 0x1F000 and <= 0x1FBFF) or (>= 0x2600 and <= 0x27BF));
            if (parts.Count > 0 && parts[^1].IsEmoji == isEmoji)
            {
                parts[^1] = (parts[^1].Text + character, isEmoji);
            }
            else
            {
                parts.Add((character, isEmoji));
            }
        }

        return parts;
    }

    /// <summary>Between two words if possible, else inside a word, never inside a character.</summary>
    private static List<string> Wrap(string paragraph, float width, Func<string, float> measure)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (measure(longer) <= width)
            {
                line = longer;
                continue;
            }

            if (line.Length > 0)
            {
                lines.Add(line);
            }

            line = "";
            foreach (var character in Characters(word))
            {
                if (line.Length > 0 && measure(line + character) > width)
                {
                    lines.Add(line);
                    line = "";
                }

                line += character;
            }
        }

        lines.Add(line);
        return lines;
    }

    private static IEnumerable<string> Characters(string text)
    {
        for (var characters = StringInfo.GetTextElementEnumerator(text); characters.MoveNext();)
        {
            yield return characters.GetTextElement();
        }
    }
}
