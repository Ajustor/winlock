using System.Collections.Concurrent;
using WinLock.Application.Ports;

namespace WinLock.Application.Tests.Fakes;

/// <summary>Records the calls made to every port, in order. Any call can be made to fail.</summary>
internal sealed class CallJournal
{
    private readonly ConcurrentQueue<string> _calls = [];

    public IReadOnlyList<string> Calls => [.. _calls];

    public ConcurrentDictionary<string, Action> During { get; } = [];

    public void Clear() => _calls.Clear();

    public void Record(string call)
    {
        _calls.Enqueue(call);
        if (During.TryGetValue(call, out var action))
        {
            action();
        }
    }

    public void Fail(string call) => During[call] = () => throw new InvalidOperationException(call);
}

internal sealed class FakeLockScreen(CallJournal journal) : ILockScreen
{
    public event Action<string>? Failed;

    public void Show() => journal.Record("screen.Show");

    public void Hide() => journal.Record("screen.Hide");

    public void RaiseFailed() => Failed?.Invoke("screen");
}

internal sealed class FakeInputBlocker(CallJournal journal) : IInputBlocker
{
    public event Action<string>? Failed;

    public void Block() => journal.Record("input.Block");

    public void Unblock() => journal.Record("input.Unblock");

    public void RaiseFailed() => Failed?.Invoke("input");
}

internal sealed class FakeWindowsSession(CallJournal journal) : IWindowsSession
{
    public event Action? Locked;

    public event Action? Unlocked;

    public event Action? SecureDesktopShown;

    public event Action<string>? Failed;

    public void StartWatchingDesktop() => journal.Record("session.Watch");

    public void StopWatchingDesktop() => journal.Record("session.Unwatch");

    public void RequestLock() => journal.Record("session.RequestLock");

    public void RaiseLocked() => Locked?.Invoke();

    public void RaiseUnlocked() => Unlocked?.Invoke();

    public void RaiseSecureDesktop() => SecureDesktopShown?.Invoke();

    public void RaiseFailed() => Failed?.Invoke("session");
}

internal sealed class FakePowerManager(CallJournal journal) : IPowerManager
{
    public void KeepAwake() => journal.Record("power.KeepAwake");

    public void AllowSleep() => journal.Record("power.AllowSleep");
}

internal sealed class FakeGuardianLink(CallJournal journal) : IGuardianLink
{
    public event Action<string>? Failed;

    public void Arm() => journal.Record("guardian.Arm");

    public void Disarm() => journal.Record("guardian.Disarm");

    public void RaiseFailed() => Failed?.Invoke("guardian");
}

internal sealed class FakeEventLog : IEventLog
{
    private readonly ConcurrentQueue<string> _messages = [];

    public IReadOnlyList<string> Messages => [.. _messages];

    public void Write(string message) => _messages.Enqueue(message);
}
