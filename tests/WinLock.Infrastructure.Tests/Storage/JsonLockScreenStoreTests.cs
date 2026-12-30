using System.Diagnostics;
using System.Text;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Storage;
using Xunit;

namespace WinLock.Infrastructure.Tests.Storage;

public sealed class JsonLockScreenStoreTests : IDisposable
{
    // Only its first and last bytes are looked at here: 640 x 360.
    private static readonly byte[] Picture = [0xFF, 0xD8, 0xFF, 0xC0, 0, 8, 8, 1, 0x68, 2, 0x80, 3, 0xFF, 0xD9];

    private readonly TemporaryDirectory _directory = new();
    private readonly MemoryLog _log = new();
    private readonly string _folder;
    private readonly string _path;
    private readonly JsonLockScreenStore _store;

    public JsonLockScreenStoreTests()
    {
        _folder = Path.Combine(_directory.Path, "WinLock");
        _path = Path.Combine(_folder, "lock-screen.json");
        _store = new JsonLockScreenStore(_path, _log);
    }

    public void Dispose()
    {
        // .NET cannot delete a junction found on its way.
        foreach (var link in new[] { _folder, _path }.Where(IsLink))
        {
            Directory.Delete(link);
        }

        _directory.Dispose();
    }

    [Fact]
    public void WithoutAnyChoiceTheScreenIsBlackAndNothingIsWritten()
    {
        Assert.Equal(SavedLockScreen.Default, _store.Load());
        Assert.False(Directory.Exists(_folder));
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void ReadsWhatItSaves()
    {
        var settings = LockScreenSettings.Photo with
        {
            BackColor = new Rgb(1, 2, 3),
            Darkening = 80,
            Message = "Réunion 👩‍💻\nà 15 h",
            ShowsTime = false,
            ClockSize = ClockSize.Small,
            Position = TextPosition.TopRight,
        };

        Assert.True(_store.TrySave(new SavedLockScreen(settings, Picture)));
        var loaded = _store.Load();

        Assert.Equal(settings, loaded.Settings);
        Assert.Equal(Picture, loaded.Picture.ToArray());
        Assert.Equal(["lock-screen.json"], Directory.GetFileSystemEntries(_folder).Select(Path.GetFileName));

        Assert.True(_store.TrySave(SavedLockScreen.Default));
        Assert.Equal(SavedLockScreen.Default, _store.Load());
        Assert.Empty(_log.Messages);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"background\":\"color\"")]
    public void ADamagedFileGivesTheBlackScreenAndIsLogged(string content)
    {
        Write(content);

        AssertBlack();
    }

    [Theory]
    [InlineData("\"darkening\": 45", "\"darkening\": 46")]
    [InlineData("\"darkening\": 45", "\"darkening\": 4500000000")]
    [InlineData("\"darkening\": 45", "\"darkening\": \"45\"")]
    [InlineData("\"darkening\": 45", "\"darkening\": 45, \"darkening\": 45")]
    [InlineData("\"darkening\": 45", "\"darkening\": 45, \"path\": \"\\\\\\\\serveur\\\\image.png\"")]
    [InlineData("\"darkening\": 45,", "")]
    [InlineData("#8A8A8A", "gray")]
    [InlineData("#000000", "")]
    [InlineData("middleCenter", "center")]
    [InlineData("\"middleCenter\"", "4")]
    [InlineData("\"middleCenter\"", "null")]
    [InlineData("\"Verrouill", "\"\\u0000Verrouill")]
    [InlineData("\"Verrouill", "\"\\uD83DVerrouill")]
    public void AnInvalidValueGivesTheBlackScreenAndIsLogged(string valid, string invalid)
    {
        Assert.True(_store.TrySave(new SavedLockScreen(LockScreenSettings.Black with { ShowsDate = true }, default)));
        var content = File.ReadAllText(_path);
        Assert.Contains(valid, content, StringComparison.Ordinal);
        Write(content.Replace(valid, invalid, StringComparison.Ordinal));

        AssertBlack();
    }

    [Theory]
    [InlineData("R0lGODlhAQABAAAAACw=")]
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAAB")]
    [InlineData("")]
    public void AnUnusablePictureLeavesTheOtherChoices(string base64)
    {
        Assert.True(_store.TrySave(new SavedLockScreen(LockScreenSettings.Photo, Picture)));
        Write(File.ReadAllText(_path).Replace(Convert.ToBase64String(Picture), base64, StringComparison.Ordinal));

        var loaded = _store.Load();

        Assert.Equal(LockScreenSettings.Photo, loaded.Settings);
        Assert.True(loaded.Picture.IsEmpty);
        Assert.Contains("picture unusable", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public void AFileOverTheLimitIsNotRead()
    {
        Directory.CreateDirectory(_folder);
        using (var file = File.Create(_path))
        {
            file.SetLength(20 * 1024 * 1024);
        }

        AssertBlack();
        Assert.Contains("more than", _log.Messages.First(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFileInUseGivesTheBlackScreen()
    {
        Assert.True(_store.TrySave(new SavedLockScreen(LockScreenSettings.Note, default)));
        using var other = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        AssertBlack();
        Assert.False(_store.TrySave(SavedLockScreen.Default));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void ALinkInPlaceOfTheFolderIsRefused()
    {
        var elsewhere = Directory.CreateDirectory(Path.Combine(_directory.Path, "elsewhere")).FullName;
        new JsonLockScreenStore(Path.Combine(elsewhere, "lock-screen.json"), _log).TrySave(new SavedLockScreen(LockScreenSettings.Note, default));
        var before = File.ReadAllBytes(Path.Combine(elsewhere, "lock-screen.json"));
        CreateJunction(_folder, elsewhere);

        AssertBlack();
        Assert.False(_store.TrySave(SavedLockScreen.Default));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(elsewhere, "lock-screen.json")));
        Assert.Single(Directory.GetFileSystemEntries(elsewhere));
    }

    [Fact]
    public void ALinkInPlaceOfTheFileIsRefusedAndNeverWrittenThrough()
    {
        // A junction, since a link to a file needs a privilege: the store opens both in the same way.
        var elsewhere = Directory.CreateDirectory(Path.Combine(_directory.Path, "elsewhere")).FullName;
        Directory.CreateDirectory(_folder);
        CreateJunction(_path, elsewhere);

        AssertBlack();
        Assert.False(_store.TrySave(SavedLockScreen.Default));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
    }

    [Fact]
    public void AnAbandonedTemporaryFileIsRemoved()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path + ".0123.tmp", "half");
        File.WriteAllText(Path.Combine(_folder, "config.json"), "other");

        Assert.True(_store.TrySave(SavedLockScreen.Default));

        Assert.Equal(["config.json", "lock-screen.json"], Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void InvalidChoicesAreNeverWritten()
    {
        Assert.Throws<ArgumentException>(() =>
            _store.TrySave(new SavedLockScreen(LockScreenSettings.Black with { Darkening = 3 }, default)));
        Assert.Throws<ArgumentException>(() => _store.TrySave(new SavedLockScreen(LockScreenSettings.Black, new byte[] { 1 })));
        Assert.False(Directory.Exists(_folder));
    }

    private static bool IsLink(string path) =>
        Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static void CreateJunction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true, RedirectStandardOutput = true, UseShellExecute = false,
        })!;
        process.WaitForExit();
        Assert.True(IsLink(link));
    }

    private void Write(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private void AssertBlack()
    {
        Assert.Equal(SavedLockScreen.Default, _store.Load());
        Assert.Contains("black screen", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }
}
