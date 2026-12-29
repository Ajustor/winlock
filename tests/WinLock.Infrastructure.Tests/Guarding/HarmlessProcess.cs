using System.Diagnostics;

namespace WinLock.Infrastructure.Tests.Guarding;

/// <summary>Child process that only waits, to be killed in place of the application.</summary>
internal sealed class HarmlessProcess : IDisposable
{
    private readonly Process _process = Process.Start(
        new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 120 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;

    public int Id => _process.Id;

    public bool HasExited => _process.HasExited;

    public void Kill() => _process.Kill();

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
        }

        _process.Dispose();
    }
}
