using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Storage;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Storage;

public sealed class JsonPairingStoreTests : IDisposable
{
    /// <summary>Written by the version before the lock key, from an empty folder.</summary>
    private const string Version1File = """
        {
          "pcId": "9qqoGwgRwjTzamzyEKhPog==",
          "phone": {
            "name": "T\u00E9l\u00E9phone de test",
            "publicKey": "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE9icBug4jUG9ptuHMl1YcgYZL7LjzdPvZ5a513ezn4t1OwKyxFr9CQnvYQbZV3lm+c+7ycpuGY6bpznFqJIc8JQ=="
          }
        }
        """;

    private readonly TemporaryDirectory _directory = new();
    private readonly string _path;

    public JsonPairingStoreTests() => _path = Path.Combine(_directory.Path, "nested", "config.json");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void DefaultPathIsInLocalAppData() => Assert.Equal(
        Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")!, "WinLock", "config.json"),
        JsonPairingStore.DefaultPath);

    [Fact]
    public void FirstLoadCreatesAPersistentPcId()
    {
        var created = new JsonPairingStore(_path).Load();
        var reloaded = new JsonPairingStore(_path).Load();

        Assert.Null(created.Phone);
        Assert.Null(reloaded.Phone);
        Assert.Equal(created.PcId.Bytes, reloaded.PcId.Bytes);
        AssertNoTemporaryFile();
    }

    [Fact]
    public void ConcurrentFirstLoadsAgreeOnThePcId()
    {
        var store = new JsonPairingStore(_path);
        var ids = new string[16];

        Parallel.For(0, ids.Length, i => ids[i] = Convert.ToHexString(store.Load().PcId.Bytes));

        Assert.Single(ids.Distinct());
    }

    [Fact]
    public void SavedPhoneIsReloadedAndThePcIdKept()
    {
        var pcId = new JsonPairingStore(_path).Load().PcId;
        new JsonPairingStore(_path).SavePhone(TestVectors.Phone);

        var state = new JsonPairingStore(_path).Load();

        Assert.Equal(pcId.Bytes, state.PcId.Bytes);
        Assert.Equal(TestVectors.PublicKey, state.Phone!.PublicKey);
        Assert.Equal(TestVectors.PhoneName, state.Phone.Name);
        AssertNoTemporaryFile();
    }

    [Fact]
    public void AVersion1FileKeepsItsPairingAndGetsTheDefaultSetting()
    {
        WriteFile(Version1File);

        var state = new JsonPairingStore(_path).Load();

        Assert.Equal(Convert.FromBase64String("9qqoGwgRwjTzamzyEKhPog=="), state.PcId.Bytes);
        Assert.Equal(TestVectors.KeyId, state.Phone!.KeyId);
        Assert.Equal(TestVectors.PhoneName, state.Phone.Name);
        Assert.False(state.Phone.CanLock);
        Assert.Null(state.Phone.Address);
        Assert.True(state.LocksWhenPhoneLeaves);
        Assert.Equal(Version1File, File.ReadAllText(_path));
    }

    [Fact]
    public void AVersion1FileStaysReadableByTheVersion1UntilANewFieldIsNeeded()
    {
        WriteFile(Version1File);
        var store = new JsonPairingStore(_path);

        store.SaveLocksWhenPhoneLeaves(false);
        Assert.Contains("lockWhenPhoneLeaves", File.ReadAllText(_path), StringComparison.Ordinal);
        store.SaveLocksWhenPhoneLeaves(true);

        Assert.Equal(Version1File.ReplaceLineEndings(), File.ReadAllText(_path).ReplaceLineEndings());
    }

    [Fact]
    public void AVersion1FileWithoutAPhoneIsStillWrittenAsSuch()
    {
        _ = new JsonPairingStore(_path).Load();

        var names = JsonNode.Parse(File.ReadAllText(_path))!.AsObject().Select(field => field.Key);

        Assert.Equal(["pcId", "phone"], names);
    }

    [Fact]
    public void AVersion1PhoneLearnsItsAddressAndKeepsTheRest()
    {
        WriteFile(Version1File);

        new JsonPairingStore(_path).SaveAddress(TestVectors.KeyId, TestVectors.Address);

        var phone = new JsonPairingStore(_path).Load().Phone!;
        Assert.Equal(TestVectors.Address, phone.Address);
        Assert.Equal(TestVectors.KeyId, phone.KeyId);
        Assert.Equal(TestVectors.PhoneName, phone.Name);
        Assert.False(phone.CanLock);
    }

    [Fact]
    public void EveryFieldIsReloaded()
    {
        var store = new JsonPairingStore(_path);
        store.SavePhone(TestVectors.Phone.WithAddress(TestVectors.Address));
        store.SaveLocksWhenPhoneLeaves(false);

        var state = new JsonPairingStore(_path).Load();

        Assert.Equal(TestVectors.LockPublicKey, state.Phone!.LockPublicKey);
        Assert.Equal(TestVectors.Address, state.Phone.Address);
        Assert.False(state.LocksWhenPhoneLeaves);
    }

    [Fact]
    public void TheAddressIsKeptOnlyForThePhoneThatProvedItsKeyAndOnlyOnce()
    {
        var store = new JsonPairingStore(_path);
        store.SaveAddress(TestVectors.KeyId, TestVectors.Address);
        Assert.Null(store.Load().Phone);

        store.SavePhone(TestVectors.Phone);
        store.SaveAddress(new byte[32], TestVectors.Address);
        store.SaveAddress(ReadOnlyMemory<byte>.Empty, TestVectors.Address);
        Assert.Null(store.Load().Phone!.Address);

        store.SaveAddress(TestVectors.LockKeyId, TestVectors.Address);
        store.SaveAddress(TestVectors.KeyId, new BluetoothAddress(9));
        Assert.Equal(TestVectors.Address, store.Load().Phone!.Address);
    }

    [Fact]
    public void ANewPairingForgetsTheLockKeyAndTheAddressOfThePreviousOneButKeepsTheSetting()
    {
        var store = new JsonPairingStore(_path);
        store.SavePhone(TestVectors.Phone.WithAddress(TestVectors.Address));
        store.SaveLocksWhenPhoneLeaves(false);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.True(PairedPhone.TryCreate(key.ExportSubjectPublicKeyInfo(), "Other", out var other));

        store.SavePhone(other);

        var state = store.Load();
        Assert.False(state.Phone!.CanLock);
        Assert.Null(state.Phone.Address);
        Assert.False(state.LocksWhenPhoneLeaves);
    }

    [Fact]
    public void ConcurrentChangesDoNotUndoEachOther()
    {
        for (var i = 0; i < 20; i++)
        {
            var store = new JsonPairingStore(Path.Combine(_directory.Path, $"{i}", "config.json"));
            Parallel.Invoke(
                () => store.SaveLocksWhenPhoneLeaves(false),
                () => store.SavePhone(TestVectors.Phone.WithAddress(TestVectors.Address)),
                () => store.SaveAddress(TestVectors.KeyId, TestVectors.Address));

            var state = store.Load();
            Assert.False(state.LocksWhenPhoneLeaves);
            Assert.Equal(TestVectors.Address, state.Phone!.Address);
            Assert.True(state.Phone.CanLock);
        }
    }

    [Fact]
    public void NewPhoneReplacesThePreviousOne()
    {
        var store = new JsonPairingStore(_path);
        store.SavePhone(TestVectors.Phone);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.True(PairedPhone.TryCreate(key.ExportSubjectPublicKeyInfo(), "Other", out var other));

        store.SavePhone(other);

        Assert.Equal(other.KeyId, store.Load().Phone!.KeyId);
    }

    [Fact]
    public void LeftoverTemporaryFileIsHarmless()
    {
        var pcId = new JsonPairingStore(_path).Load().PcId;
        File.WriteAllText(_path + ".tmp", "{ interrupted");

        var store = new JsonPairingStore(_path);
        Assert.Equal(pcId.Bytes, store.Load().PcId.Bytes);
        store.SavePhone(TestVectors.Phone);

        Assert.Equal(TestVectors.KeyId, store.Load().Phone!.KeyId);
        AssertNoTemporaryFile();
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"phone":null}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA=="}""")]
    [InlineData("""{"pcId":null,"phone":null}""")]
    [InlineData("""{"pcId":"AAAA","phone":null}""")]
    [InlineData("""{"pcId":"***","phone":null}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":null,"other":1}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"Pixel"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"Pixel","publicKey":"AAAA"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"","publicKey":"{key}"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"a","publicKey":"{key}","lockPublicKey":"AAAA"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"a","publicKey":"{key}","lockPublicKey":"{key}"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"name":"a","publicKey":"{key}","bluetoothAddress":"12"}}""")]
    [InlineData("""{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":null,"lockWhenPhoneLeaves":"no"}""")]
    public void CorruptFileIsReportedAndLeftUntouched(string content)
    {
        content = content.Replace("{key}", Convert.ToBase64String(TestVectors.PublicKey), StringComparison.Ordinal);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, content);
        var before = File.ReadAllBytes(_path);
        var store = new JsonPairingStore(_path);

        var error = Assert.Throws<PairingStoreException>(store.Load);
        Assert.Throws<PairingStoreException>(() => store.SavePhone(TestVectors.Phone));

        Assert.Contains(_path, error.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    [Fact]
    public void FileWithInvalidTextIsReported()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path, [.. """{"pcId":"AAAAAAAAAAAAAAAAAAAAAA==","phone":{"publicKey":"AAAA","name":"""u8, 0x22, 0xC3, 0x28, 0x22, 0x7D, 0x7D]);

        Assert.Throws<PairingStoreException>(new JsonPairingStore(_path).Load);
    }

    [Fact]
    public void LockedFileIsReportedAndKept()
    {
        var store = new JsonPairingStore(_path);
        store.SavePhone(TestVectors.Phone);

        using (File.Open(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<PairingStoreException>(store.Load);
        }

        Assert.NotNull(store.Load().Phone);
    }

    [Fact]
    public void FailedReplacementKeepsThePreviousFile()
    {
        var store = new JsonPairingStore(_path);
        var pcId = store.Load().PcId;

        // Readable, but cannot be replaced while it is open without FileShare.Delete.
        using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<PairingStoreException>(() => store.SavePhone(TestVectors.Phone));
        }

        var state = store.Load();
        Assert.Equal(pcId.Bytes, state.PcId.Bytes);
        Assert.Null(state.Phone);
    }

    [Fact]
    public void DirectoryInPlaceOfTheFileIsReported()
    {
        Directory.CreateDirectory(_path);

        Assert.Throws<PairingStoreException>(new JsonPairingStore(_path).Load);
    }

    [Fact]
    public void StartingOverKeepsTheCorruptFileAsideAndCreatesANewOne()
    {
        var now = new DateTimeOffset(2026, 12, 29, 11, 30, 5, TimeSpan.Zero);
        var store = new JsonPairingStore(_path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        foreach (var content in (string[])["first", "second"])
        {
            File.WriteAllText(_path, content);
            Assert.Null(store.StartOver(now).Phone);
        }

        Assert.Equal("first", File.ReadAllText(_path + ".20261229-113005.bak"));
        Assert.Equal("second", File.ReadAllText(_path + ".20261229-113005-2.bak"));
        Assert.Null(store.Load().Phone);
    }

    [Fact]
    public void StartingOverWithoutAFileCreatesIt()
    {
        var store = new JsonPairingStore(_path);

        var state = store.StartOver(DateTimeOffset.UnixEpoch);

        Assert.Equal(state.PcId.Bytes, store.Load().PcId.Bytes);
        AssertNoTemporaryFile();
    }

    [Fact]
    public void StartingOverFailsWithoutLosingAFileThatCannotBeMoved()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "corrupt");
        var store = new JsonPairingStore(_path);

        using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<PairingStoreException>(() => store.StartOver(DateTimeOffset.UnixEpoch));
        }

        Assert.Equal("corrupt", File.ReadAllText(_path));
        AssertNoTemporaryFile();
    }

    [Fact]
    public void FileIsReadableJson()
    {
        new JsonPairingStore(_path).SavePhone(TestVectors.Phone);

        var text = File.ReadAllText(_path, Encoding.UTF8);

        Assert.Contains("\"pcId\"", text, StringComparison.Ordinal);
        Assert.Contains($"\"publicKey\": \"{Convert.ToBase64String(TestVectors.PublicKey)}\"", text, StringComparison.Ordinal);
    }

    private void WriteFile(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, content);
    }

    private void AssertNoTemporaryFile() =>
        Assert.Equal([_path], Directory.GetFiles(Path.GetDirectoryName(_path)!));
}
