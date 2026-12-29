using System.Security.Cryptography;

namespace WinLock.Infrastructure.Input;

/// <summary>
/// Decides what happens to each event seen by the hooks. Called from their callbacks: no allocation,
/// no wait, no I/O. Only the hook thread calls it; the counters are read elsewhere.
/// </summary>
internal sealed class InputFilter
{
    private const uint KeyReleasedFlag = 0x80;
    private const uint KeyInjectedFlag = 0x10;
    private const uint MouseInjectedFlag = 0x01;

    // Documented signature of the mouse events that Windows makes from a finger or a pen.
    private const nuint TouchSignatureMask = 0xFFFFFF00;
    private const nuint TouchSignature = 0xFF515700;

    private readonly bool[] _heldBefore = new bool[256];
    private readonly bool[] _pressBlocked = new bool[256];

    public InputCounters Counters { get; } = new();

    /// <summary>
    /// Marks the events injected to check the hooks. Random, so that no other program uses it by chance,
    /// and always below the touch signature.
    /// </summary>
    public nuint ProbeTag { get; } = (nuint)RandomNumberGenerator.GetInt32(1, int.MaxValue);

    /// <summary>The key or button was already down when the blocking started: its release must pass.</summary>
    public void MarkHeld(int virtualKey) => _heldBefore[virtualKey] = true;

    /// <returns>True if the event must be dropped.</returns>
    public bool OnKeyboard(uint virtualKey, uint flags, nuint extraInfo)
    {
        Interlocked.Increment(ref Counters.KeyboardEvents);
        if ((flags & KeyInjectedFlag) != 0)
        {
            if (extraInfo == ProbeTag)
            {
                return true;
            }

            Interlocked.Increment(ref Counters.InjectedPassed);
            return false;
        }

        return OnPhysicalButton(virtualKey & 0xFF, (flags & KeyReleasedFlag) != 0, ref Counters.KeysBlocked);
    }

    /// <returns>True if the event must be dropped.</returns>
    public bool OnMouse(uint message, uint mouseData, uint flags, nuint extraInfo)
    {
        Interlocked.Increment(ref Counters.MouseEvents);

        // A finger is physical input, even if Windows marks the resulting mouse event as injected.
        var isTouch = (extraInfo & TouchSignatureMask) == TouchSignature;
        if ((flags & MouseInjectedFlag) != 0 && !isTouch)
        {
            if (extraInfo == ProbeTag)
            {
                return true;
            }

            Interlocked.Increment(ref Counters.InjectedPassed);
            return false;
        }

        if (isTouch)
        {
            Interlocked.Increment(ref Counters.TouchBlocked);
        }

        if (ButtonOf(message, mouseData, out var isUp) is not 0 and var button)
        {
            return OnPhysicalButton(button, isUp, ref Counters.ClicksBlocked);
        }

        const uint mouseMove = 0x0200;
        Interlocked.Increment(ref message == mouseMove ? ref Counters.MovesBlocked : ref Counters.WheelBlocked);
        return true;
    }

    private bool OnPhysicalButton(uint virtualKey, bool isUp, ref long pressesBlocked)
    {
        if (!isUp)
        {
            _pressBlocked[virtualKey] = true;
            Interlocked.Increment(ref pressesBlocked);
            return true;
        }

        // Windows still believes that a key pressed before the lock is down: dropping its release would
        // leave it stuck. Auto-repeat blocks presses of that same key, hence the two arrays.
        var mustPass = _heldBefore[virtualKey] || !_pressBlocked[virtualKey];
        _heldBefore[virtualKey] = false;
        _pressBlocked[virtualKey] = false;
        if (mustPass)
        {
            Interlocked.Increment(ref Counters.HeldReleasesPassed);
        }

        return !mustPass;
    }

    /// <returns>Virtual key of the button (VK_LBUTTON...), or 0 for a move or the wheel.</returns>
    private static uint ButtonOf(uint message, uint mouseData, out bool isUp)
    {
        isUp = message is 0x0202 or 0x0205 or 0x0208 or 0x020C;
        return message switch
        {
            0x0201 or 0x0202 => 0x01,
            0x0204 or 0x0205 => 0x02,
            0x0207 or 0x0208 => 0x04,
            0x020B or 0x020C => (mouseData >> 16) == 1 ? 0x05u : 0x06u,
            _ => 0,
        };
    }
}

/// <summary>Totals only: nothing here tells which key was pressed.</summary>
internal sealed class InputCounters
{
    public long KeysBlocked;
    public long ClicksBlocked;
    public long WheelBlocked;
    public long MovesBlocked;
    public long TouchBlocked;
    public long HeldReleasesPassed;
    public long InjectedPassed;

    /// <summary>Every event, probes included: proves that the hook is alive. Never written to the log.</summary>
    public long KeyboardEvents;

    /// <inheritdoc cref="KeyboardEvents"/>
    public long MouseEvents;

    public string Summarize() =>
        $"Physical input blocked: {Read(ref KeysBlocked)} key presses, {Read(ref ClicksBlocked)} clicks, "
        + $"{Read(ref WheelBlocked)} wheel steps, {Read(ref MovesBlocked)} moves, of which {Read(ref TouchBlocked)} "
        + $"mouse events from touch. Passed: {Read(ref InjectedPassed)} simulated events, "
        + $"{Read(ref HeldReleasesPassed)} releases of keys held before the lock.";

    private static long Read(ref long counter) => Interlocked.Read(ref counter);
}
