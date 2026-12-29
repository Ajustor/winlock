using WinLock.Infrastructure.Logging;
using WinLock.Infrastructure.Tests.Storage;
using Xunit;

namespace WinLock.Infrastructure.Tests.Logging;

public sealed class FileLogTests : IDisposable
{
    private const int MaxBytes = 2000;

    private readonly TemporaryDirectory _temporary = new();
    private readonly string _directory;
    private readonly string _path;

    public FileLogTests()
    {
        _directory = Path.Combine(_temporary.Path, "logs");
        _path = Path.Combine(_directory, "winlock.log");
    }

    public void Dispose() => _temporary.Dispose();

    [Fact]
    public void DefaultDirectoryIsInLocalAppData() => Assert.Equal(
        Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")!, "WinLock", "logs"), FileLog.DefaultDirectory);

    [Fact]
    public void AnotherProcessWritesToItsOwnFile()
    {
        using var log = new FileLog(_directory, name: "guardian");
        log.Write("line");

        Assert.False(File.Exists(_path));
        Assert.True(File.Exists(Path.Combine(_directory, "guardian.log")));
    }

    [Fact]
    public void EachLineIsReadableAtOnceAndKeptByTheNextRun()
    {
        using (var log = new FileLog(_directory))
        {
            log.Write("première");
            Assert.EndsWith("  première", Assert.Single(ReadLines()), StringComparison.Ordinal);
        }

        using (var log = new FileLog(_directory))
        {
            log.Write("second");
            Assert.Equal(2, ReadLines().Length);
        }
    }

    [Fact]
    public void TheFolderStaysBounded()
    {
        using var log = new FileLog(_directory, MaxBytes);
        for (var i = 0; i < 500; i++)
        {
            log.Write($"message {i}");
        }

        // Not DirectoryInfo.GetFiles: its lengths are stale while a file is open.
        var files = Directory.GetFiles(_directory);
        Assert.Equal(2, files.Length);
        Assert.All(files, file => Assert.InRange(new FileInfo(file).Length, 1, MaxBytes));
        Assert.EndsWith("message 499", ReadLines()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheFileStaysBoundedWhenItCannotBeMoved()
    {
        using var log = new FileLog(_directory, MaxBytes);
        log.Write("first");
        using var blocker = File.Open(
            Path.Combine(_directory, "winlock.previous.log"), FileMode.Create, FileAccess.Write, FileShare.None);

        for (var i = 0; i < 100; i++)
        {
            log.Write($"message {i}");
        }

        Assert.InRange(new FileInfo(_path).Length, 1, MaxBytes);
        Assert.EndsWith("message 99", ReadLines()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void LongMessagesAreCut()
    {
        using var log = new FileLog(_directory);

        log.Write(new string('x', 100_000));

        Assert.InRange(new FileInfo(_path).Length, 1, 5000);
    }

    [Fact]
    public void AnUnusableFolderNeverThrows()
    {
        File.WriteAllText(_directory, "a file in place of the folder");

        using var log = new FileLog(_directory);
        log.Write("lost");

        File.Delete(_directory);
        log.Write("written");
        Assert.Single(ReadLines());
    }

    [Fact]
    public void WritingAfterDisposalIsIgnored()
    {
        var log = new FileLog(_directory);
        log.Dispose();

        log.Write("too late");

        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void ConcurrentMessagesAreAllWrittenWhole()
    {
        using var log = new FileLog(_directory);

        Parallel.For(0, 200, i => log.Write($"message {i}"));

        Assert.Equal(200, ReadLines().Select(line => line[(line.IndexOf("message", StringComparison.Ordinal))..]).Distinct().Count());
    }

    private string[] ReadLines()
    {
        using var stream = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
    }
}
