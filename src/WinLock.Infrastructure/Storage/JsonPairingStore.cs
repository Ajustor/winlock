using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Cryptography;

namespace WinLock.Infrastructure.Storage;

/// <summary>
/// Stores the PC identifier, the paired phone and the settings in a JSON file. A file that cannot be
/// understood is an error: replacing it would silently drop the pairing.
/// </summary>
/// <remarks>
/// The fields added since the version 1 are optional, and written only when they say something: a version
/// 1 file loads as it is, and stays readable by the version 1 until one of them is needed. From then on,
/// the version 1 reports the file as unreadable, without changing it.
/// </remarks>
public sealed class JsonPairingStore : IPairingStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        // Saving would drop the fields it does not know.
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
        Update(state => state with { Phone = phone });
    }

    public void SaveAddress(ReadOnlyMemory<byte> keyId, BluetoothAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Update(state => state.Phone is { Address: null } phone && phone.Owns(keyId.Span)
            ? state with { Phone = phone.WithAddress(address) }
            : state);
    }

    public void SaveLocksWhenPhoneLeaves(bool isEnabled) =>
        Update(state => state with { LocksWhenPhoneLeaves = isEnabled });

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

    /// <summary>Starts from the file, so that no change can undo another one.</summary>
    private void Update(Func<PairingState, PairingState> change)
    {
        lock (_lock)
        {
            Guard(() =>
            {
                var state = LoadOrCreate();
                var changed = change(state);
                if (changed != state)
                {
                    Write(changed, overwrite: true);
                }

                return changed;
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
            BluetoothAddress? address = null;
            if (!IsKey(stored.PublicKey)
                || (stored.LockPublicKey is not null && !IsKey(stored.LockPublicKey))
                || (stored.BluetoothAddress is not null && !BluetoothAddress.TryParse(stored.BluetoothAddress, out address))
                || !PairedPhone.TryCreate(stored.PublicKey, stored.Name, out phone, stored.LockPublicKey, address))
            {
                throw new JsonException("'phone' is invalid.");
            }
        }

        return new PairingState(new PcId(file.PcId), phone, file.LockWhenPhoneLeaves ?? true);
    }

    private static bool IsKey(byte[] spki)
    {
        var isKey = P256PublicKey.TryImport(spki, out var key);
        key?.Dispose();
        return isKey;
    }

    /// <summary>
    /// Writes beside the target, then renames, so that a crash leaves either the old or the new file.
    /// Without <paramref name="overwrite"/>, fails if another process has just created the file.
    /// </summary>
    private void Write(PairingState state, bool overwrite)
    {
        var phone = state.Phone is null
            ? null
            : new PhoneEntry(
                state.Phone.Name,
                state.Phone.PublicKey.ToArray(),
                state.Phone.CanLock ? state.Phone.LockPublicKey.ToArray() : null,
                state.Phone.Address?.ToHex());
        var file = new ConfigFile(state.PcId.Bytes.ToArray(), phone, state.LocksWhenPhoneLeaves ? null : false);
        var json = JsonSerializer.SerializeToUtf8Bytes(file, Options);

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = _path + ".tmp";
        using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(json);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, _path, overwrite);
    }

    /// <param name="PcId">16 bytes.</param>
    /// <param name="Phone">Written even if null: the version 1 requires it.</param>
    /// <param name="LockWhenPhoneLeaves">Absent means true.</param>
    private sealed record ConfigFile(
        byte[] PcId,
        PhoneEntry? Phone,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LockWhenPhoneLeaves = null);

    private sealed record PhoneEntry(
        string Name,
        byte[] PublicKey,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? LockPublicKey = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BluetoothAddress = null);
}
