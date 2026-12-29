using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Input;

/// <summary>Blocks the physical input with low-level hooks, on a new thread for each lock.</summary>
public sealed class InputBlocker(IEventLog log) : IInputBlocker, IDisposable
{
    private static readonly TimeSpan SummaryPeriod = TimeSpan.FromSeconds(2);

    private volatile HookThread? _hooks;
    private HookProbe? _probe;
    private Timer? _summaryTimer;
    private string _lastSummary = "";

    public event Action<string>? Failed;

    public void Block()
    {
        if (_hooks is not null)
        {
            throw new InvalidOperationException("The input is already blocked.");
        }

        var filter = new InputFilter();

        // Kept even if the start fails: Unblock must then remove whatever was installed.
        _hooks = new HookThread(filter, log, reason => Failed?.Invoke(reason));
        _hooks.Start();
        log.Write("Keyboard and mouse hooks installed.");

        _probe = new HookProbe(filter, new ProbeInjector(filter.ProbeTag), TimeProvider.System, reason => Failed?.Invoke(reason));
        _probe.Start();

        // The process can be killed at any time: do not wait for the end to write the totals.
        _summaryTimer = new Timer(_ => WriteSummary(filter), null, SummaryPeriod, SummaryPeriod);
    }

    public void Unblock()
    {
        if (_hooks is not { } hooks)
        {
            return;
        }

        _summaryTimer?.Dispose();
        _summaryTimer = null;

        // Before the hooks: a probe that they no longer catch would reach the desktop.
        _probe?.Dispose();
        _probe = null;

        // Throws if the hooks may still be there; a later call then tries again.
        hooks.Stop();
        _hooks = null;
        log.Write("Keyboard and mouse hooks removed.");
        WriteSummary(hooks.Filter);
    }

    /// <summary>
    /// Runs the action once the hook thread has answered; at once if nothing is blocked. From any thread.
    /// </summary>
    public void Ping(Action answered)
    {
        ArgumentNullException.ThrowIfNull(answered);
        if (_hooks is { } hooks)
        {
            hooks.Ping(answered);
        }
        else
        {
            answered();
        }
    }

    /// <summary>Only once the input is unblocked: this does not remove the hooks.</summary>
    public void Dispose()
    {
        _summaryTimer?.Dispose();
        _probe?.Dispose();
    }

    private void WriteSummary(InputFilter filter)
    {
        var summary = filter.Counters.Summarize();
        if (Interlocked.Exchange(ref _lastSummary, summary) != summary)
        {
            log.Write(summary);
        }
    }
}
