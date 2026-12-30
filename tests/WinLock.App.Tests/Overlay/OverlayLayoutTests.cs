using System.Drawing;
using WinLock.App.Overlay;
using WinLock.Domain;
using Xunit;

namespace WinLock.App.Tests.Overlay;

public sealed class OverlayLayoutTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 9, 30, 20, 0, 0);

    private readonly Bitmap _surface = new(1, 1);
    private readonly Graphics _graphics;

    public OverlayLayoutTests() => _graphics = Graphics.FromImage(_surface);

    public static TheoryData<int, int, uint> Monitors => new()
    {
        { 1280, 720, 96 },
        { 1920, 1080, 96 },
        { 1920, 1080, 144 },
        { 1366, 768, 96 },
        { 2560, 1600, 144 },
        { 3840, 2160, 192 },
        { 3840, 2160, 288 },
        { 1080, 1920, 96 },
        { 1080, 1920, 168 },
        { 5120, 1440, 96 },
        { 3440, 1440, 120 },
        { 800, 600, 96 },
        { 1024, 768, 192 },
    };

    private static string[] Messages =>
    [
        "",
        LockScreenSettings.Black.Message,
        LockScreenSettings.Note.Message,
        new string('W', ScreenMessage.MaxLength),
        ScreenMessage.Clean(string.Concat(Enumerable.Repeat("Wm ", 60))),
        ScreenMessage.Clean(string.Concat(Enumerable.Repeat("👩‍💻", 60))),
        ScreenMessage.Clean("W\nW\nW\n" + new string('W', 114)),
    ];

    public void Dispose()
    {
        _graphics.Dispose();
        _surface.Dispose();
    }

    [Theory]
    [MemberData(nameof(Monitors))]
    public void EverythingStaysOnTheScreenAtEveryPositionAndMinute(int width, int height, uint dpi)
    {
        var monitor = new Size(width, height);
        var shift = OverlayText.MaxShift * dpi / 96f;
        var limits = RectangleF.Inflate(new RectangleF(Point.Empty, monitor), -shift, -shift);
        foreach (var position in Enum.GetValues<TextPosition>())
        {
            foreach (var message in Messages)
            {
                var settings = LockScreenSettings.Photo with { Position = position, Message = message };
                var lines = OverlayText.Create(settings, Now, releaseIn: 100);
                var placed = OverlayLayout.Place(_graphics, settings, lines, monitor, dpi);

                Assert.All(placed, line => Assert.True(limits.Contains(line.Box), $"{position} {line}"));
                AssertStacked(placed);
                AssertComplete(lines, placed);

                // At least 9 pixels at 100 % scale, even on the smallest monitor.
                Assert.All(
                    placed.Where(line => line.Kind == OverlayLineKind.Notice),
                    line => Assert.True(line.FontSize >= 9 * dpi / 96f, $"{line}"));
            }
        }
    }

    [Fact]
    public void TheSizesAreThoseOfTheModel()
    {
        // 1280 pixels: one unit of the model is 12.8 pixels.
        var placed = Place(LockScreenSettings.Photo, new Size(1280, 720));

        Assert.Equal([128, 24.3f, 23, 17.3f], placed.Select(line => MathF.Round(line.FontSize, 1)));
        Assert.All(placed, line => Assert.Equal(64, line.Box.X, 1));
        Assert.Equal(720 - 64, placed[^1].Box.Bottom, 1);
        Assert.Equal(("Segoe UI Light", "Segoe UI"), (placed[0].FontName, placed[1].FontName));

        // Same proportions on a larger monitor.
        var larger = Place(LockScreenSettings.Photo, new Size(2560, 1440));
        Assert.Equal(placed[0].FontSize * 2, larger[0].FontSize, 2);
    }

    [Theory]
    [InlineData(ClockSize.Small, 48.6)]
    [InlineData(ClockSize.Medium, 71.7)]
    [InlineData(ClockSize.Large, 128)]
    public void TheTimeHasThreeSizes(ClockSize size, double pixels) =>
        Assert.Equal(pixels, Place(LockScreenSettings.Black with { ClockSize = size }, new Size(1280, 720))[0].FontSize, 1);

    [Fact]
    public void ThePositionMovesTheBlockAndAlignsItsLines()
    {
        foreach (var position in Enum.GetValues<TextPosition>())
        {
            var placed = Place(LockScreenSettings.Black with { Position = position }, new Size(1280, 720));
            var (column, row) = ((int)position % 3, (int)position / 3);

            Assert.All(placed, line => Assert.Equal(
                column switch { 0 => 64, 1 => 640, _ => 1216 },
                column switch { 0 => line.Box.Left, 1 => (line.Box.Left + line.Box.Right) / 2, _ => line.Box.Right },
                0));
            Assert.Equal(
                row switch { 0 => 64, 1 => 360, _ => 656 },
                row switch { 0 => placed[0].Box.Top, 1 => (placed[0].Box.Top + placed[^1].Box.Bottom) / 2, _ => placed[^1].Box.Bottom },
                0);
        }
    }

    [Fact]
    public void AnEmojiIsWrittenInItsOwnFont()
    {
        var placed = Place(LockScreenSettings.Black with { Message = "Je reviens 👍🏽 vite" }, new Size(1280, 720));

        var parts = placed.Where(line => line.Kind == OverlayLineKind.Message).ToList();
        Assert.Equal(["Je reviens ", "👍🏽", " vite"], parts.Select(part => part.Text));
        Assert.Equal(["Segoe UI", "Segoe UI Emoji", "Segoe UI"], parts.Select(part => part.FontName));
        Assert.Equal(parts[0].Box.Right, parts[1].Box.Left, 2);
    }

    private static void AssertStacked(List<PlacedLine> placed)
    {
        foreach (var (line, next) in placed.Zip(placed.Skip(1)))
        {
            Assert.True(next.Box.Top == line.Box.Top || next.Box.Top >= line.Box.Bottom - 0.01f, $"{line} {next}");
        }
    }

    /// <summary>Nothing is lost but the spaces between two lines, and no character is cut.</summary>
    private static void AssertComplete(List<OverlayLine> lines, List<PlacedLine> placed)
    {
        static string Join(IEnumerable<string> texts) => string.Concat(string.Concat(texts).Where(character => !char.IsWhiteSpace(character)));

        Assert.Equal(Join(lines.Select(line => line.Text)), Join(placed.Select(line => line.Text)));
        Assert.All(placed, line => Assert.Equal(line.Text, string.Concat(line.Text.EnumerateRunes().Select(rune => rune.ToString()))));
        Assert.Equal(
            lines.Where(line => line.Kind == OverlayLineKind.Notice).Select(line => line.Text),
            placed.Where(line => line.Kind == OverlayLineKind.Notice).Select(line => line.Text));
    }

    private List<PlacedLine> Place(LockScreenSettings settings, Size monitor) =>
        OverlayLayout.Place(_graphics, settings, OverlayText.Create(settings, Now, releaseIn: null), monitor, 96);
}
