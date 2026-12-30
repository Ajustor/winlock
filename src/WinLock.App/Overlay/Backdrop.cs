using WinLock.Domain;

namespace WinLock.App.Overlay;

/// <summary>
/// What is decided and drawn before a monitor needs it: the background, and colours in which the notices can
/// be read on it.
/// </summary>
internal sealed class Backdrop : IDisposable
{
    /// <summary>Longest side of the reduced picture on which the contrast is measured.</summary>
    private const int SampleSide = 960;

    // The rest are details too small to hide a letter.
    private const double ReadablePart = 0.98;

    private static readonly double[] LinearValues = [.. Enumerable.Range(0, 256).Select(value => Rgb.Linear((byte)value))];

    private Backdrop(LockScreenSettings settings, Rgb color, Bitmap? picture, Rgb textColor, Func<Rgb, bool, bool> isReadable)
    {
        Settings = settings;
        Color = color;
        Picture = picture;
        TextColor = textColor;
        IsReadable = isReadable(textColor, false);

        // The colour of the user first, then black or white, one of which can be read on any plain colour.
        // On a picture both can fail: only then, a black plate under the line.
        Rgb? readable = new[] { textColor, Rgb.White, Rgb.Black }.Where(ink => isReadable(ink, true)).Cast<Rgb?>().FirstOrDefault();
        HasPlate = readable is null;
        NoticeColor = readable ?? (textColor.IsReadableOn(Rgb.Black) ? textColor : Rgb.White);
    }

    /// <summary>Black screen with its text: always ready.</summary>
    public static Backdrop Default { get; } = Plain(LockScreenSettings.Black);

    public LockScreenSettings Settings { get; }

    /// <summary>Under everything else.</summary>
    public Rgb Color { get; }

    /// <summary>Covers the monitor, or null.</summary>
    public Bitmap? Picture { get; }

    public Rgb TextColor { get; }

    public Rgb NoticeColor { get; }

    /// <summary>Whether the notices are written on black instead of the background.</summary>
    public bool HasPlate { get; }

    /// <summary>Whether every text could be read in the colour of the user.</summary>
    public bool IsReadable { get; }

    /// <summary>Without any picture: the plain colour, or black in place of a picture that is not there.</summary>
    public static Backdrop Plain(LockScreenSettings settings)
    {
        var isColor = settings.Background == LockScreenBackground.Color;
        var color = isColor ? settings.BackColor : Rgb.Black;

        // A text chosen for a bright picture could not be read on this black.
        var textColor = isColor || settings.TextColor.IsReadableOn(color) ? settings.TextColor : LockScreenSettings.Black.TextColor;
        return new Backdrop(settings, color, null, textColor, (ink, _) => ink.IsReadableOn(color));
    }

    /// <summary>Slow: never on the way to a lock.</summary>
    /// <param name="settings">Choices of the user.</param>
    /// <param name="display">What will be drawn: covers the monitor, or a reduction of it.</param>
    /// <param name="sample">From <see cref="CreateSample"/>.</param>
    /// <param name="monitor">Physical pixels.</param>
    /// <param name="dpi">96 at 100 % scale.</param>
    /// <param name="hasCountdown">Whether a debug build adds its line.</param>
    public static Backdrop WithPicture(
        LockScreenSettings settings, PixelImage display, PixelImage sample, Size monitor, uint dpi, bool hasCountdown)
    {
        using var surface = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(surface);
        var lines = OverlayLayout.Place(
            graphics, settings, OverlayText.Create(settings, DateTime.Now, hasCountdown ? 100 : null), monitor, dpi);

        // Wherever the shift against burn-in puts the lines.
        var shift = OverlayText.MaxShift * dpi / 96f;
        lines = lines.ConvertAll(line => line with { Box = RectangleF.Inflate(line.Box, shift, shift) });
        var table = PixelImage.DarkeningTable(settings.Darkening);
        var picture = display.ToBitmap(settings.Darkening);
        try
        {
            return new Backdrop(settings, Rgb.Black, picture, settings.TextColor, (ink, noticesOnly) => lines
                .Where(line => !noticesOnly || line.Kind == OverlayLineKind.Notice)
                .All(line => IsReadableOn(sample, table, line.Box, (float)sample.Size.Width / monitor.Width, ink)));
        }
        catch
        {
            picture.Dispose();
            throw;
        }
    }

    /// <summary>The preview and the monitor measure the same pixels: they always agree.</summary>
    public static PixelImage CreateSample(PixelImage source, Size monitor)
    {
        var ratio = (float)SampleSide / Math.Max(monitor.Width, monitor.Height);
        return source.Cover(new Size(
            Math.Max(1, (int)Math.Round(monitor.Width * ratio)), Math.Max(1, (int)Math.Round(monitor.Height * ratio))));
    }

    public void Dispose() => Picture?.Dispose();

    private static bool IsReadableOn(PixelImage sample, byte[] table, RectangleF box, float scale, Rgb ink)
    {
        var area = Rectangle.Intersect(
            Rectangle.FromLTRB(
                (int)(box.Left * scale), (int)(box.Top * scale), (int)(box.Right * scale) + 1, (int)(box.Bottom * scale) + 1),
            new Rectangle(Point.Empty, sample.Size));
        var luminance = ink.Luminance;
        var readable = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var pixel = sample[x, y];
                var behind = (0.2126 * LinearValues[table[(byte)(pixel >> 16)]])
                    + (0.7152 * LinearValues[table[(byte)(pixel >> 8)]])
                    + (0.0722 * LinearValues[table[(byte)pixel]]);
                readable += Rgb.Contrast(luminance, behind) >= Rgb.MinimumContrast ? 1 : 0;
            }
        }

        return readable >= area.Width * area.Height * ReadablePart;
    }
}
