using System.ComponentModel;
using System.Runtime.InteropServices;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Power;

/// <summary>
/// Windows ties the request to the thread that made it: a dedicated thread holds it, whichever thread
/// calls this class.
/// </summary>
public sealed class PowerManager : IPowerManager
{
    private const uint Awake =
        NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED | NativeMethods.ES_DISPLAY_REQUIRED;

    private Request? _request;

    public void KeepAwake()
    {
        if (_request is null)
        {
            var request = new Request();
            request.Start();
            _request = request;
        }
    }

    public void AllowSleep()
    {
        _request?.End();
        _request = null;
    }

    private sealed class Request
    {
        private readonly TaskCompletionSource<int> _started = new();
        private readonly TaskCompletionSource _ended = new();

        public void Start()
        {
            new Thread(Run) { Name = "Keep awake", IsBackground = true }.Start();
            if (_started.Task.Result is not 0 and var error)
            {
                throw new Win32Exception(error);
            }
        }

        public void End() => _ended.TrySetResult();

        private void Run()
        {
            if (NativeMethods.SetThreadExecutionState(Awake) == 0)
            {
                _started.SetResult(Math.Max(1, Marshal.GetLastPInvokeError()));
                return;
            }

            _started.SetResult(0);
            _ended.Task.Wait();
            _ = NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
        }
    }
}
