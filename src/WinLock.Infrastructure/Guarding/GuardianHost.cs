using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WinLock.Application.Guarding;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Session;

namespace WinLock.Infrastructure.Guarding;

/// <summary>The application, seen from its guardian.</summary>
internal interface IWatchedApp : IDisposable
{
    /// <summary>Set as soon as the process has ended, whatever ended it.</summary>
    WaitHandle Exited { get; }

    void End();
}

/// <summary>Holds a handle to a process: its identifier cannot be given to another one meanwhile.</summary>
internal sealed class WatchedProcess : IWatchedApp
{
    private readonly Process _process;
    private readonly EventWaitHandle _exited;

    /// <summary>Throws if the process does not exist, or cannot be watched and ended.</summary>
    public WatchedProcess(int processId)
    {
        _process = Process.GetProcessById(processId);
        try
        {
            _exited = new EventWaitHandle(false, EventResetMode.ManualReset);
            _exited.SafeWaitHandle.Dispose();
            _exited.SafeWaitHandle = new SafeWaitHandle(_process.SafeHandle.DangerousGetHandle(), ownsHandle: false);
        }
        catch
        {
            _process.Dispose();
            throw;
        }
    }

    public WaitHandle Exited => _exited;

    /// <summary>Path of the executable.</summary>
    public string? Path => _process.MainModule?.FileName;

    public void End()
    {
        try
        {
            _process.Kill();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            // Already ending, or tried again at the next step.
        }
    }

    public void Dispose()
    {
        _exited.Dispose();
        _process.Dispose();
    }
}

/// <summary>
/// Main loop of the guardian process. A single thread listens, beats and locks: its beats prove that it
/// is able to lock.
/// </summary>
public sealed class GuardianHost
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ArmedPeriod = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan IdlePeriod = TimeSpan.FromSeconds(1);

    private readonly IWatchedApp _app;
    private readonly GuardChannel _channel;
    private readonly WaitHandle _received;
    private readonly AppWatch _watch;
    private readonly TimeProvider _time;
    private readonly Func<int> _lockWorkStation;
    private readonly IEventLog _log;
    private GuardMessage _last;
    private long _lastBeat;
    private bool _hasExited;
    private int _requests;
    private bool _isEnding;

    internal GuardianHost(
        IWatchedApp app,
        GuardChannel channel,
        WaitHandle received,
        AppWatch watch,
        TimeProvider time,
        Func<int> lockWorkStation,
        IEventLog log)
    {
        _app = app;
        _channel = channel;
        _received = received;
        _watch = watch;
        _time = time;
        _lockWorkStation = lockWorkStation;
        _log = log;
    }

    /// <summary>
    /// Watches the application until there is nothing left to watch. Throws, having done nothing, if the
    /// given process is not the application, or does not serve the pipe.
    /// </summary>
    /// <param name="pipeName">Pipe served by the application.</param>
    /// <param name="appId">Process of the application.</param>
    /// <param name="appPath">Only executable that is accepted as the application.</param>
    /// <param name="log">Diagnostic log.</param>
    public static void Watch(string pipeName, int appId, string appPath, IEventLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        using var app = new WatchedProcess(appId);
        if (!string.Equals(app.Path, appPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("The process to watch is not the application.");
        }

        // Windows ends the processes from the highest level to the lowest, and starts at 0x280. The
        // application must go first: a shutdown can be cancelled halfway, with its black screen gone.
        const uint lastApplicationLevel = 0x100;
        if (!NativeMethods.SetProcessShutdownParameters(lastApplicationLevel, 0))
        {
            log.Write($"Shutdown order unchanged (error {Marshal.GetLastPInvokeError()}).");
        }

        var pipe = GuardPipe.Connect(pipeName, appId, ConnectTimeout);

        // Not disposed: the channel may still signal it, and the process is about to end.
        var received = new AutoResetEvent(false);
        using var channel = new GuardChannel(pipe, () => received.Set(), log);
        log.Write("Watching the application.");
        var watch = new AppWatch(TimeProvider.System, WindowsLock.IsSessionLocked);
        new GuardianHost(app, channel, received, watch, TimeProvider.System, WindowsLock.Request, log).Run();
    }

    internal void Run()
    {
        while (true)
        {
            try
            {
                Wait();
                Listen();
                if (!Act(_watch.Decide()))
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                // Giving up would leave the session without a guardian.
                _log.Write($"Unexpected error: {exception}");
                Thread.Sleep(ArmedPeriod);
            }
        }
    }

    private void Wait()
    {
        if (_hasExited)
        {
            // Its handle stays set: waiting for it again would return at once.
            Thread.Sleep(ArmedPeriod);
        }
        else if (WaitHandle.WaitAny([_app.Exited, _received], _watch.IsArmed ? ArmedPeriod : IdlePeriod) == 0)
        {
            _hasExited = true;
            _watch.OnAppExited();
            _log.Write($"The application stopped{(_watch.IsArmed ? " while armed" : "")}.");
        }
    }

    private void Listen()
    {
        var isAnswerDue = _time.GetElapsedTime(_lastBeat) >= SilenceDetector.BeatPeriod;
        while (_channel.TryReceive(out var message))
        {
            // A beat needs no answer of its own; an order does, at once.
            isAnswerDue |= message != _last;
            if (message.IsArmed != _last.IsArmed)
            {
                _log.Write(message.IsArmed ? "Armed." : "Disarmed.");
            }

            _last = message;
            _requests = 0;
            _isEnding = false;
            _watch.OnBeat(message.IsArmed);
        }

        if (_channel.IsClosed)
        {
            _watch.OnChannelClosed();
        }
        else if (isAnswerDue)
        {
            _lastBeat = _time.GetTimestamp();
            _channel.Send(_last);
        }
    }

    /// <returns>False once there is nothing left to do.</returns>
    private bool Act(GuardAction action)
    {
        const int loggedRequests = 5;
        switch (action)
        {
            case GuardAction.LockWindows:
                // Act first: writing to the disk can be slow.
                var error = _lockWorkStation();
                if (++_requests <= loggedRequests)
                {
                    var reason = _hasExited ? "stopped" : "no longer answers";
                    _log.Write($"The application {reason}. Windows lock, request {_requests}: {(error == 0 ? "accepted" : $"refused, error {error}")}.");
                }

                break;
            case GuardAction.EndApp:
                _app.End();
                if (!_isEnding)
                {
                    _isEnding = true;
                    _log.Write("Windows is locked and the application is frozen: ending it.");
                }

                break;
            case GuardAction.Exit:
                _log.Write("Nothing left to watch.");
                return false;
            default:
                break;
        }

        return true;
    }
}
