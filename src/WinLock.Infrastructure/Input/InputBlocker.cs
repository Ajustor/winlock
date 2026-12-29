using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Input;

/// <summary>Blocks the physical input with low-level hooks, on a new thread for each lock.</summary>
public sealed class InputBlocker(IEventLog log) : IInputBlocker, IDisposable
{
    private static readonly TimeSpan SummaryPeriod = TimeSpan.FromSeconds(2);

    private HookThread? _hooks;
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

        // Throws if the hooks may still be there; a later call then tries again.
        hooks.Stop();
        _hooks = null;
        log.Write("Keyboard and mouse hooks removed.");
        WriteSummary(hooks.Filter);
    }

    /// <summary>Only once the input is unblocked: this does not remove the hooks.</summary>
    public void Dispose() => _summaryTimer?.Dispose();

    private void WriteSummary(InputFilter filter)
    {
        var summary = filter.Counters.Summarize();
        if (Interlocked.Exchange(ref _lastSummary, summary) != summary)
        {
            log.Write(summary);
        }
    }
}
