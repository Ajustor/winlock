using System.Security.Cryptography;
using System.Text;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Storage;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Storage;

public sealed class JsonPairingStoreTests : IDisposable
{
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

    private void AssertNoTemporaryFile() =>
        Assert.Equal([_path], Directory.GetFiles(Path.GetDirectoryName(_path)!));
}
