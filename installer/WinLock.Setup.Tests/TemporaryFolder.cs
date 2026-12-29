using System;
using System.IO;

namespace WinLock.Setup.Tests;

internal sealed class TemporaryFolder : IDisposable
{
    public string Root { get; } = Directory.CreateDirectory(
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"winlock-setup-{Guid.NewGuid():N}")).FullName;

    public string Path(string name) => System.IO.Path.Combine(Root, name);

    public string Write(string name, string text = "x")
    {
        var path = Path(name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
        return path;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
