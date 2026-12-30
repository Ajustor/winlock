using System.Text.Json;
using System.Text.Json.Serialization;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.Infrastructure.Storage;

/// <summary>
/// Stores the lock screen in one JSON file, picture included: the choices and the picture are replaced
/// together, and there is no path to follow. Apart from the pairing, so that a damaged file costs nothing
/// more than the black screen.
/// </summary>
public sealed class JsonLockScreenStore : ILockScreenStore
{
    // The picture in base64, then the rest.
    private const int MaxFileBytes = (SavedLockScreen.MaxPictureBytes / 3 * 4) + (64 * 1024);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Lock _lock = new();
    private readonly string _folder;
    private readonly string _name;
    private readonly IEventLog _log;

    public JsonLockScreenStore(string path, IEventLog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(log);
        var fullPath = Path.GetFullPath(path);
        _folder = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("A root is not a file.", nameof(path));
        _name = Path.GetFileName(fullPath);
        _log = log;
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLock", "lock-screen.json");

    public SavedLockScreen Load()
    {
        lock (_lock)
        {
            try
            {
                using var folder = LinkFreeFolder.Open(_folder);
                return Parse(folder.Read(_name, MaxFileBytes));
            }
            catch (FileNotFoundException)
            {
                // Nothing was chosen yet.
                return SavedLockScreen.Default;
            }
            catch (Exception exception)
            {
                // Whatever it is, a lock needs a screen.
                _log.Write($"Lock screen settings unusable, black screen instead: {Describe(exception)}");
                return SavedLockScreen.Default;
            }
        }
    }

    public bool TrySave(SavedLockScreen lockScreen)
    {
        ArgumentNullException.ThrowIfNull(lockScreen);
        var (settings, picture) = lockScreen;
        if (!settings.IsValid || !(picture.IsEmpty || SavedLockScreen.IsPicture(picture.Span)))
        {
            throw new ArgumentException("Invalid lock screen.", nameof(lockScreen));
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(
            new LockScreenFile(
                settings.Background,
                settings.BackColor.ToString(),
                settings.Darkening,
                settings.TextColor.ToString(),
                settings.Message,
                settings.ShowsTime,
                settings.ShowsDate,
                settings.ClockSize,
                settings.Position,
                settings.OtherMonitors,
                picture.IsEmpty ? null : picture.ToArray()),
            Options);
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                using var folder = LinkFreeFolder.Open(_folder);
                folder.Write(_name, json);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write($"Lock screen settings not saved: {Describe(exception)}");
                return false;
            }
        }
    }

    private SavedLockScreen Parse(byte[] json)
    {
        var file = JsonSerializer.Deserialize<LockScreenFile>(json, Options)
            ?? throw new JsonException("The file contains nothing.");
        if (!Rgb.TryParse(file.BackColor, out var backColor) || !Rgb.TryParse(file.TextColor, out var textColor))
        {
            throw new JsonException("A colour is invalid.");
        }

        var settings = new LockScreenSettings
        {
            Background = file.Background,
            BackColor = backColor,
            Darkening = file.Darkening,
            TextColor = textColor,
            Message = file.Message,
            ShowsTime = file.ShowsTime,
            ShowsDate = file.ShowsDate,
            ClockSize = file.ClockSize,
            Position = file.Position,
            OtherMonitors = file.OtherMonitors,
        };
        if (!settings.IsValid)
        {
            throw new JsonException("A value is outside its limits.");
        }

        if (file.Picture is { } picture && !SavedLockScreen.IsPicture(picture))
        {
            _log.Write("Lock screen picture unusable, black background instead.");
            return new SavedLockScreen(settings, default);
        }

        return new SavedLockScreen(settings, file.Picture);
    }

    private static string Describe(Exception exception) =>
        exception.InnerException is { } inner ? $"{exception.Message} {inner.Message}" : exception.Message;

    /// <param name="Background">« color » or « picture ».</param>
    /// <param name="BackColor">« #RRGGBB ».</param>
    /// <param name="Darkening">Percent.</param>
    /// <param name="TextColor">« #RRGGBB ».</param>
    /// <param name="Message">As cleaned.</param>
    /// <param name="ShowsTime">Whether the time is displayed.</param>
    /// <param name="ShowsDate">Whether the date is displayed.</param>
    /// <param name="ClockSize">« small », « medium » or « large ».</param>
    /// <param name="Position">« topLeft » to « bottomRight ».</param>
    /// <param name="OtherMonitors">« black » or « sameBackground ».</param>
    /// <param name="Picture">JPEG.</param>
    private sealed record LockScreenFile(
        LockScreenBackground Background,
        string BackColor,
        int Darkening,
        string TextColor,
        string Message,
        bool ShowsTime,
        bool ShowsDate,
        ClockSize ClockSize,
        TextPosition Position,
        OtherMonitors OtherMonitors,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? Picture = null);
}
