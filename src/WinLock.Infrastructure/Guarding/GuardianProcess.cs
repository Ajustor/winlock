using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Guarding;

/// <summary>Starts the guardian installed next to this executable, and nowhere else.</summary>
internal sealed class GuardianLauncher(IEventLog log) : IGuardianLauncher
{
    public const string FileName = "WinLock.Guardian.exe";

    public IGuardianPeer Launch(Action changed)
    {
        // Not the current folder nor PATH: this process is elevated.
        var folder = Path.GetDirectoryName(Environment.ProcessPath)
            ?? throw new InvalidOperationException("The folder of the application is unknown.");
        var path = Path.Combine(folder, FileName);
        return new GuardianProcess(path, folder, changed, log);
    }
}

/// <summary>Guardian process and the pipe that this process serves for it.</summary>
internal sealed class GuardianProcess : IGuardianPeer
{
    private readonly IEventLog _log;
    private readonly Action _changed;
    private readonly CancellationTokenSource _stop = new();
    private readonly NamedPipeServerStream _pipe;
    private readonly Process _process;
    private volatile GuardChannel? _channel;

    public GuardianProcess(string path, string folder, Action changed, IEventLog log)
    {
        _log = log;
        _changed = changed;

        // Served before the guardian starts: nobody else can take the name.
        var name = GuardPipe.NewName();
        _pipe = GuardPipe.CreateServer(name);
        try
        {
            var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = folder };
            start.ArgumentList.Add(name);
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            _process = Process.Start(start) ?? throw new InvalidOperationException("The guardian did not start.");
        }
        catch
        {
            _pipe.Dispose();
            _stop.Dispose();
            throw;
        }

        _process.Exited += (_, _) => _changed();
        _process.EnableRaisingEvents = true;
        _ = Task.Run(AcceptAsync);
    }

    public bool IsConnected => _channel is not null;

    public bool IsClosed => _channel?.IsClosed ?? false;

    public bool HasExited => _process.HasExited;

    public bool TryReceive(out GuardMessage message)
    {
        message = default;
        return _channel?.TryReceive(out message) ?? false;
    }

    public void Send(GuardMessage message) => _channel?.Send(message);

    public void Terminate()
    {
        try
        {
            _process.Kill();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            _log.Write($"The guardian could not be ended: {exception.Message}");
        }
    }

    public void Leave()
    {
        _stop.Cancel();
        _channel?.Dispose();
        _pipe.Dispose();
    }

    public void Dispose()
    {
        Leave();
        _process.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            // The process object holds a handle: the identifier cannot be given to another process.
            await GuardPipe.AcceptAsync(_pipe, _process.Id, _log, _stop.Token).ConfigureAwait(false);
            _channel = new GuardChannel(_pipe, _changed, _log);
            _changed();
        }
        catch (Exception exception)
        {
            // Never connected: the owner gives up after a delay, and starts again.
            if (!_stop.IsCancellationRequested)
            {
                _log.Write($"Guard channel: {exception}");
            }
        }
    }
}
