using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>
/// Thread de surveillance : bureau sécurisé, verrou Windows, vie des hooks, bilans. Tout ce qui écrit ou attend
/// se fait ici, jamais dans les callbacks.
/// </summary>
internal sealed unsafe class DesktopWatcher : IDisposable
{
    private static readonly TimeSpan LockRetry = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ProbePeriod = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ProbeDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan SummaryPeriod = TimeSpan.FromSeconds(2);

    private readonly SpikeLog _log;
    private readonly InputFilter _filter;
    private readonly RawInputMonitor _rawInput;
    private readonly bool _lockOnSwitch;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile bool _stopping;
    private volatile bool _switchSignaled;
    private volatile bool _sessionLocked;

    private string _desktop = "Default";
    private long _switchTime;
    private bool _lockPending;
    private int _lockAttempts;
    private long _lastLockAttempt;

    private long _lastProbe = Stopwatch.GetTimestamp();
    private bool _probePending;
    private long _keyboardSeenBefore;
    private long _mouseSeenBefore;
    private bool _keyboardProbeSent;
    private bool _mouseProbeSent;
    private long _probesSeen;
    private long _probesMissed;
    private long _probesRefused;

    private long _lastSummary = Stopwatch.GetTimestamp();
    private string _summary = "";

    public DesktopWatcher(InputFilter filter, RawInputMonitor rawInput, bool lockOnSwitch, SpikeLog log)
    {
        _filter = filter;
        _rawInput = rawInput;
        _lockOnSwitch = lockOnSwitch;
        _log = log;
        _thread = new Thread(Run) { Name = "Surveillance", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void OnDesktopSwitched()
    {
        _switchSignaled = true;
        _wake.Set();
    }

    public void OnSessionLocked()
    {
        _sessionLocked = true;
        _wake.Set();
    }

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        if (_thread.Join(1000))
        {
            _wake.Dispose();
        }
    }

    private void Run()
    {
        var finalWritten = false;
        while (!_stopping)
        {
            _ = _wake.WaitOne(100);
            CheckDesktop();
            LockIfNeeded();
            ProbeHooks();

            if (DeadMan.Imminent && !finalWritten)
            {
                finalWritten = true;
                WriteSummary();
                _log.Write("Libération automatique : arrêt du process.");
            }
            else if (Elapsed(_lastSummary) >= SummaryPeriod)
            {
                WriteSummary();
            }
        }

        WriteSummary();
    }

    private void CheckDesktop()
    {
        var signaled = _switchSignaled;
        _switchSignaled = false;

        var desktop = InputDesktopName();
        var changed = desktop != _desktop;
        if (changed)
        {
            _log.Write($"Bureau d'entrée : {_desktop} -> {desktop}");
            _desktop = desktop;
        }

        // L'événement seul suffit : une bascule trop brève peut échapper au sondage.
        if (_lockOnSwitch && !_lockPending && !_sessionLocked && (signaled || (changed && desktop != "Default")))
        {
            _lockPending = true;
            _lockAttempts = 0;
            _switchTime = Stopwatch.GetTimestamp();
            _log.Write($"Bascule de bureau : verrou Windows demandé (cause : {(signaled ? "événement" : "sondage")}, bureau {desktop}).");
        }
    }

    private void LockIfNeeded()
    {
        if (!_lockPending)
        {
            return;
        }

        if (_sessionLocked)
        {
            _lockPending = false;
            _log.Write($"Verrou Windows confirmé {Elapsed(_switchTime).TotalMilliseconds:F0} ms après la bascule, {_lockAttempts} appel(s).");
            return;
        }

        if (_lockAttempts > 0 && Elapsed(_lastLockAttempt) < LockRetry)
        {
            return;
        }

        _lockAttempts++;
        _lastLockAttempt = Stopwatch.GetTimestamp();
        var accepted = NativeMethods.LockWorkStation();
        var error = accepted ? 0 : Marshal.GetLastPInvokeError();
        _log.Write($"LockWorkStation, appel {_lockAttempts}, bureau {_desktop} : {(accepted ? "accepté" : $"refusé, erreur {error}")}");
    }

    /// <summary>
    /// Injecte un déplacement nul et un relâchement de touche non attribuée, tous deux marqués, puis vérifie que
    /// les hooks les ont vus. Les hooks les suppriment. Suspendu hors du bureau normal, où l'injection n'aboutit pas.
    /// </summary>
    private void ProbeHooks()
    {
        if (_desktop != "Default" || _sessionLocked)
        {
            _probePending = false;
            _lastProbe = Stopwatch.GetTimestamp();
            return;
        }

        if (_probePending && Elapsed(_lastProbe) >= ProbeDelay)
        {
            _probePending = false;
            CheckProbe("clavier", _keyboardProbeSent, Interlocked.Read(ref _filter.Counters.KeyboardProbeSeen) > _keyboardSeenBefore);
            CheckProbe("souris", _mouseProbeSent, Interlocked.Read(ref _filter.Counters.MouseProbeSeen) > _mouseSeenBefore);
        }

        if (_probePending || Elapsed(_lastProbe) < ProbePeriod)
        {
            return;
        }

        _probePending = true;
        _lastProbe = Stopwatch.GetTimestamp();
        _keyboardSeenBefore = Interlocked.Read(ref _filter.Counters.KeyboardProbeSeen);
        _mouseSeenBefore = Interlocked.Read(ref _filter.Counters.MouseProbeSeen);

        var key = new NativeMethods.Input
        {
            Type = NativeMethods.INPUT_KEYBOARD,
            KeyVirtualKey = 0xE8, // code non attribué
            KeyFlags = NativeMethods.KEYEVENTF_KEYUP,
            KeyExtraInfo = InputFilter.ProbeTag,
        };
        var move = new NativeMethods.Input
        {
            Type = NativeMethods.INPUT_MOUSE,
            MouseFlags = NativeMethods.MOUSEEVENTF_MOVE,
            MouseExtraInfo = InputFilter.ProbeTag,
        };
        _keyboardProbeSent = NativeMethods.SendInput(1, &key, sizeof(NativeMethods.Input)) == 1;
        _mouseProbeSent = NativeMethods.SendInput(1, &move, sizeof(NativeMethods.Input)) == 1;
    }

    private void CheckProbe(string hook, bool sent, bool seen)
    {
        if (seen)
        {
            _probesSeen++;
        }
        else if (sent)
        {
            _probesMissed++;
            _log.Write($"SONDE : événement injecté mais non vu par le hook {hook}. Premier plan : {WindowInfo.Describe(NativeMethods.GetForegroundWindow())}");
        }
        else
        {
            _probesRefused++;
            _log.Write($"SONDE : SendInput refusé ({hook}), aucune conclusion sur le hook.");
        }
    }

    private void WriteSummary()
    {
        _lastSummary = Stopwatch.GetTimestamp();
        var summary = $"{_filter.Counters.Summarize()} | {_rawInput.Summarize()} | sondes non vues {_probesMissed}, refusées {_probesRefused}";
        if (summary != _summary)
        {
            _summary = summary;
            _log.Write($"BILAN {summary}, vues {_probesSeen}");
        }
    }

    private static string InputDesktopName()
    {
        const uint desktopReadObjects = 0x0001;
        const int nameIndex = 2;

        var desktop = NativeMethods.OpenInputDesktop(0, false, desktopReadObjects);
        if (desktop == 0)
        {
            return $"inaccessible (erreur {Marshal.GetLastPInvokeError()})";
        }

        try
        {
            var name = stackalloc char[128];
            return NativeMethods.GetUserObjectInformation(desktop, nameIndex, name, 128 * sizeof(char), out _)
                ? new string(name)
                : "inconnu";
        }
        finally
        {
            _ = NativeMethods.CloseDesktop(desktop);
        }
    }

    private static TimeSpan Elapsed(long since) => Stopwatch.GetElapsedTime(since);
}
