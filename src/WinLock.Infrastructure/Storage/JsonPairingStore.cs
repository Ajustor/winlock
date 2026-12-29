using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Cryptography;

namespace WinLock.Infrastructure.Storage;

/// <summary>
/// Stores the PC identifier and the paired phone in a JSON file. A file that cannot be understood is
/// an error: replacing it would silently drop the pairing.
/// </summary>
public sealed class JsonPairingStore : IPairingStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        // SavePhone would drop the fields it does not know.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    private readonly Lock _lock = new();
    private readonly string _path;

    public JsonPairingStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLock", "config.json");

    public PairingState Load()
    {
        lock (_lock)
        {
            return Guard(LoadOrCreate);
        }
    }

    public void SavePhone(PairedPhone phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        lock (_lock)
        {
            Guard(() =>
            {
                var state = LoadOrCreate() with { Phone = phone };
                Write(state, overwrite: true);
                return state;
            });
        }
    }

    /// <summary>
    /// Sets the current file aside and starts over with a new <see cref="PcId"/> and no phone. For a
    /// file that <see cref="Load"/> cannot use, and only if the user agrees.
    /// </summary>
    /// <param name="now">Used to name the backup.</param>
    /// <exception cref="PairingStoreException">
    /// The file could not be moved or created. If it was not moved, it is left untouched.
    /// </exception>
    public PairingState StartOver(DateTimeOffset now)
    {
        lock (_lock)
        {
            return Guard(() =>
            {
                if (File.Exists(_path))
                {
                    File.Move(_path, FindBackupPath(now), overwrite: false);
                }

                return LoadOrCreate();
            });
        }
    }

    private string FindBackupPath(DateTimeOffset now)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"{_path}.{now:yyyyMMdd-HHmmss}.bak");
        for (var i = 2; File.Exists(path); i++)
        {
            path = string.Create(CultureInfo.InvariantCulture, $"{_path}.{now:yyyyMMdd-HHmmss}-{i}.bak");
        }

        return path;
    }

    private PairingState Guard(Func<PairingState> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new PairingStoreException($"Cannot use the configuration file '{_path}': {exception.Message}", exception);
        }
    }

    private PairingState LoadOrCreate()
    {
        byte[] json;
        try
        {
            json = File.ReadAllBytes(_path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            var state = new PairingState(PcId.Create(), Phone: null);
            Write(state, overwrite: false);
            return state;
        }

        return Parse(json);
    }

    private static PairingState Parse(byte[] json)
    {
        var file = JsonSerializer.Deserialize<ConfigFile>(json, Options)
            ?? throw new JsonException("The file contains no configuration.");
        if (file.PcId.Length != PcId.Length)
        {
            throw new JsonException($"'pcId' must be {PcId.Length} bytes long.");
        }

        PairedPhone? phone = null;
        if (file.Phone is { } stored)
        {
            if (!P256PublicKey.TryImport(stored.PublicKey, out var key)
                || !PairedPhone.TryCreate(stored.PublicKey, stored.Name, out phone))
            {
                throw new JsonException("'phone' is invalid.");
            }

            key.Dispose();
        }

        return new PairingState(new PcId(file.PcId), phone);
    }

    /// <summary>
    /// Writes beside the target, then renames, so that a crash leaves either the old or the new file.
    /// Without <paramref name="overwrite"/>, fails if another process has just created the file.
    /// </summary>
    private void Write(PairingState state, bool overwrite)
    {
        var phone = state.Phone is null ? null : new PhoneEntry(state.Phone.Name, state.Phone.PublicKey.ToArray());
        var json = JsonSerializer.SerializeToUtf8Bytes(new ConfigFile(state.PcId.Bytes.ToArray(), phone), Options);

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = _path + ".tmp";
        using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(json);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, _path, overwrite);
    }

    private sealed record ConfigFile(byte[] PcId, PhoneEntry? Phone);

    private sealed record PhoneEntry(string Name, byte[] PublicKey);
}
