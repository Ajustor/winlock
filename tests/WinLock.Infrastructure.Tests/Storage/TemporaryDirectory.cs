namespace WinLock.Infrastructure.Tests.Storage;

internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("WinLock.Tests-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
