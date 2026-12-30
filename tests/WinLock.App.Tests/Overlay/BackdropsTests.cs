using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using WinLock.App.Appearance;
using WinLock.App.Overlay;
using WinLock.Application.Ports;
using WinLock.Domain;
using Xunit;

namespace WinLock.App.Tests.Overlay;

public sealed class BackdropsTests : IDisposable
{
    private static readonly MonitorArea Primary = new(new Rectangle(0, 0, 640, 360), 96, true);
    private static readonly MonitorArea Second = new(new Rectangle(640, 0, 300, 400), 96, false);
    private static readonly byte[] Picture =
        PictureFile.Convert(Pictures.Create(64, 36, (_, _) => Color.SteelBlue, ImageFormat.Png)).Picture!;

    private readonly ManualContext _thread = new();
    private readonly Log _log = new();
    private readonly List<MonitorArea> _monitors = [Primary, Second];
    private readonly Backdrops _backdrops;

    public BackdropsTests() =>
        _backdrops = new Backdrops(new UiThread(_thread), () => [.. _monitors], hasCountdown: false, _log);

    public void Dispose() => _backdrops.Dispose();

    [Fact]
    public void BeforeAnyChoiceTheScreenIsBlack() => Assert.Same(Backdrop.Default, _backdrops.For(Primary));

    [Fact]
    public void APictureIsOnlyUsedOnceItIsReady()
    {
        var isReady = false;
        _backdrops.Ready += () => isReady = true;

        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, Picture));

        // What a lock would get at once: black, but with the text of the user.
        Assert.Null(_backdrops.For(Primary).Picture);
        Assert.Equal((LockScreenSettings.Photo, Rgb.Black), (_backdrops.For(Primary).Settings, _backdrops.For(Primary).Color));
        Assert.False(isReady);

        _thread.RunNext();

        Assert.True(isReady);
        Assert.Equal(Primary.Bounds.Size, _backdrops.For(Primary).Picture!.Size);
        Assert.Equal(Second.Bounds.Size, _backdrops.For(Second).Picture!.Size);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void ANewMonitorIsBlackUntilItsPictureIsReady()
    {
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, Picture));
        _thread.RunNext();
        var ready = _backdrops.For(Primary);
        _backdrops.Hold();
        var third = new MonitorArea(new Rectangle(0, 0, 200, 100), 144, false);
        _monitors[1] = third;

        _backdrops.Prepare();

        Assert.Null(_backdrops.For(third).Picture);
        Assert.Same(ready, _backdrops.For(Primary));
        _thread.RunNext();
        Assert.Equal(new Size(200, 100), _backdrops.For(third).Picture!.Size);
        Assert.Null(_backdrops.For(Second).Picture);
        Assert.Same(ready, _backdrops.For(Primary));
    }

    [Fact]
    public void ChoicesMadeDuringALockWaitForTheNextOne()
    {
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Note, default));
        _backdrops.Hold();

        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Discreet, default));

        Assert.Equal(LockScreenSettings.Note, _backdrops.For(Primary).Settings);
        Assert.Equal(LockScreenSettings.Discreet, _backdrops.Chosen.Settings);
        _backdrops.Release();
        Assert.Equal(LockScreenSettings.Discreet, _backdrops.For(Primary).Settings);
    }

    [Fact]
    public void AnOlderPictureNeverReplacesNewerChoices()
    {
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, Picture));
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Note, default));
        _thread.RunNext();

        Assert.Equal((LockScreenSettings.Note, null), (_backdrops.For(Primary).Settings, _backdrops.For(Primary).Picture));
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void AnUnusablePictureLeavesABlackBackgroundAndOneMessage()
    {
        // The right first and last bytes, and nothing that makes a picture between them.
        byte[] damaged = [.. Picture.AsSpan(0, 200), 0xFF, 0xD9];
        Assert.True(SavedLockScreen.IsPicture(damaged));
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, damaged));
        _thread.RunNext();
        _backdrops.Prepare();

        Assert.Null(_backdrops.For(Primary).Picture);
        Assert.Equal(LockScreenSettings.Photo.Message, _backdrops.For(Primary).Settings.Message);
        Assert.Contains("black background", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingPictureLeavesABlackBackground()
    {
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, default));

        Assert.Null(_backdrops.For(Primary).Picture);
        Assert.Equal(Rgb.Black, _backdrops.For(Primary).Color);
    }

    [Fact]
    public void NothingIsMadeForTheMonitorsThatStayBlack()
    {
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo with { OtherMonitors = OtherMonitors.Black }, Picture));
        _thread.RunNext();

        Assert.NotNull(_backdrops.For(Primary).Picture);
        Assert.Null(_backdrops.For(Second).Picture);
    }

    [Fact]
    public void AMonitorBeyondTheLimitStaysBlack()
    {
        _monitors[1] = new MonitorArea(new Rectangle(0, 0, 7680, 4320), 96, false);
        _backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, Picture));
        _thread.RunNext();

        Assert.NotNull(_backdrops.For(Primary).Picture);
        Assert.Null(_backdrops.For(_monitors[1]).Picture);
    }

    [Fact]
    public void PreparingNeverThrows()
    {
        using var backdrops = new Backdrops(
            new UiThread(_thread), () => throw new InvalidOperationException("No monitor."), hasCountdown: false, _log);

        backdrops.Use(new SavedLockScreen(LockScreenSettings.Photo, Picture));

        Assert.Null(backdrops.For(Primary).Picture);
        Assert.Contains("not prepared", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureToPaintIsWrittenOnce()
    {
        _backdrops.ReportPaintFailure(new ArgumentException("x"));
        _backdrops.ReportPaintFailure(new ArgumentException("x"));

        Assert.Single(_log.Messages);
    }

    private sealed class Log : IEventLog
    {
        public ConcurrentQueue<string> Messages { get; } = [];

        public void Write(string message) => Messages.Enqueue(message);
    }

    /// <summary>Thread of the windows: runs what is posted when the test asks for it.</summary>
    private sealed class ManualContext : SynchronizationContext
    {
        private readonly BlockingCollection<Action> _posted = [];

        public override void Post(SendOrPostCallback d, object? state) => _posted.Add(() => d(state));

        public void RunNext()
        {
            Assert.True(_posted.TryTake(out var action, TimeSpan.FromSeconds(30)));
            action();
        }
    }
}
