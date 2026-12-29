namespace WinLock.Application.Guarding;

/// <param name="Name">Written to the log.</param>
/// <param name="Ask">
/// Makes the thread run the given action as soon as it can, without waiting for it. The action never
/// blocks. If there is nothing to check at the moment, runs it at once.
/// </param>
public sealed record Responder(string Name, Action<Action> Ask);

/// <summary>
/// Proves that the threads the lock relies on really work, unlike a timer, which would go on beating in
/// a frozen application. A round ends once every thread has answered. The threads are asked separately:
/// one may legitimately be waiting for another.
/// </summary>
public sealed class Pulse
{
    private readonly IReadOnlyList<Responder> _responders;
    private readonly Action _answered;
    private volatile Round? _round;

    /// <param name="responders">Threads to check.</param>
    /// <param name="answered">Called once per round, by the last thread to answer: must not block.</param>
    public Pulse(IReadOnlyList<Responder> responders, Action answered)
    {
        ArgumentNullException.ThrowIfNull(responders);
        ArgumentNullException.ThrowIfNull(answered);
        _responders = responders;
        _answered = answered;
    }

    /// <summary>Threads that have not answered yet; empty between two rounds.</summary>
    public IReadOnlyList<string> Silent => _round?.Silent(_responders) ?? [];

    /// <summary>
    /// Starts a round. Does nothing while the previous one is not over: requests must not pile up in a
    /// frozen thread. Always called from the same thread.
    /// </summary>
    public void Ask()
    {
        if (_round is not null)
        {
            return;
        }

        var round = new Round(_responders.Count);
        _round = round;
        if (_responders.Count == 0)
        {
            End();
            return;
        }

        for (var i = 0; i < _responders.Count; i++)
        {
            var index = i;
            try
            {
                _responders[i].Ask(() =>
                {
                    if (round.Answer(index))
                    {
                        End();
                    }
                });
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The thread cannot even be asked: same as no answer.
            }
        }
    }

    private void End()
    {
        _round = null;
        _answered();
    }

    private sealed class Round(int count)
    {
        private readonly int[] _hasAnswered = new int[count];
        private int _remaining = count;

        /// <returns>True for the last answer.</returns>
        public bool Answer(int index) =>
            Interlocked.Exchange(ref _hasAnswered[index], 1) == 0 && Interlocked.Decrement(ref _remaining) == 0;

        public string[] Silent(IReadOnlyList<Responder> responders) =>
            [.. responders.Where((_, i) => Volatile.Read(ref _hasAnswered[i]) == 0).Select(responder => responder.Name)];
    }
}
