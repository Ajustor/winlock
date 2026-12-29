namespace WinLock.Infrastructure.Input;

/// <summary>Injects the events that the hooks must see, and drop.</summary>
internal interface IProbeInjector
{
    /// <summary>False when nothing can be concluded: Windows shows a secure desktop.</summary>
    bool CanProbe { get; }

    /// <summary>May last as long as Windows waits for a slow hook: about one second.</summary>
    void InjectKey();

    /// <inheritdoc cref="InjectKey"/>
    void InjectMove();
}

/// <summary>
/// Both events are harmless if a hook is missing and lets them through. A failed injection is not
/// reported: the hook sees nothing, which is what the probe looks for.
/// </summary>
internal sealed unsafe class ProbeInjector(nuint tag) : IProbeInjector
{
    public bool CanProbe => Session.InputDesktop.Describe() == Session.InputDesktop.UserDesktop;

    /// <summary>
    /// Release, without a press, of a key code that Windows leaves unassigned: no character, no
    /// shortcut, no key left down.
    /// </summary>
    public void InjectKey()
    {
        const uint keyboard = 1;
        const uint keyUp = 0x0002;
        const ushort unassignedKey = 0xE8;

        var input = new NativeMethods.Input { Type = keyboard, VirtualKey = unassignedKey, KeyFlags = keyUp, KeyExtraInfo = tag };
        _ = NativeMethods.SendInput(1, &input, sizeof(NativeMethods.Input));
    }

    /// <summary>
    /// One pixel aside and back, in one call so that no other event slips in between. Absolute, since
    /// the pointer speed could reduce a relative move to nothing, which the hook would not see.
    /// </summary>
    public void InjectMove()
    {
        if (!NativeMethods.GetCursorPos(out var start))
        {
            return;
        }

        // Towards a monitor: beyond the edge, the pointer would not move.
        var aside = start with { X = start.X + 1 };
        if (NativeMethods.MonitorFromPoint(aside, 0) == 0)
        {
            aside.X = start.X - 1;
        }

        var inputs = stackalloc NativeMethods.Input[2] { MoveTo(aside), MoveTo(start) };
        _ = NativeMethods.SendInput(2, inputs, sizeof(NativeMethods.Input));
    }

    private NativeMethods.Input MoveTo(NativeMethods.Point point)
    {
        // MOVE | VIRTUALDESK | ABSOLUTE
        const uint flags = 0x0001 | 0x4000 | 0x8000;
        const int virtualLeft = 76;
        const int virtualTop = 77;
        const int virtualWidth = 78;
        const int virtualHeight = 79;

        return new NativeMethods.Input
        {
            MouseX = Normalize(point.X, NativeMethods.GetSystemMetrics(virtualLeft), NativeMethods.GetSystemMetrics(virtualWidth)),
            MouseY = Normalize(point.Y, NativeMethods.GetSystemMetrics(virtualTop), NativeMethods.GetSystemMetrics(virtualHeight)),
            MouseFlags = flags,
            MouseExtraInfo = tag,
        };
    }

    /// <summary>Centre of the pixel, on the scale of 65536 steps that Windows uses for the whole desktop.</summary>
    internal static int Normalize(int pixel, int origin, int length) =>
        (int)((((pixel - origin) * 65536L) + 32768) / Math.Max(1, length));
}
