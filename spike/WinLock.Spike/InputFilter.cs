namespace WinLock.Spike;

/// <summary>
/// Décide du sort de chaque événement vu par les hooks. Appelé dans les callbacks : ni allocation, ni attente, ni E/S.
/// Un seul thread écrit (celui des hooks) ; les compteurs sont lus ailleurs.
/// </summary>
internal sealed class InputFilter
{
    /// <summary>Marque des événements de la sonde de vie (« WLSK »).</summary>
    public const nuint ProbeTag = 0x574C534B;

    private const uint KeyInjectedFlag = 0x10;
    private const uint MouseInjectedFlag = 0x01;
    private const nuint TouchSignatureMask = 0xFFFFFF00;
    private const nuint TouchSignature = 0xFF515700;

    private readonly bool[] _heldAtLock = new bool[256];
    private readonly bool[] _downBlocked = new bool[256];

    public InputCounters Counters { get; } = new();

    /// <summary>Touche ou bouton déjà enfoncé au verrouillage : son relâchement devra passer.</summary>
    public void MarkHeld(int virtualKey) => _heldAtLock[virtualKey] = true;

    /// <returns>Vrai si l'événement doit être supprimé.</returns>
    public bool OnKeyboard(uint virtualKey, bool isUp, uint flags, nuint extraInfo)
    {
        if ((flags & KeyInjectedFlag) != 0)
        {
            if (extraInfo == ProbeTag)
            {
                Interlocked.Increment(ref Counters.KeyboardProbeSeen);
                return true;
            }

            Interlocked.Increment(ref Counters.KeyInjectedPassed);
            return false;
        }

        return OnPhysicalButton(virtualKey & 0xFF, isUp, ref Counters.KeyDownBlocked, ref Counters.KeyUpBlocked);
    }

    /// <returns>Vrai si l'événement doit être supprimé.</returns>
    public bool OnMouse(uint message, uint mouseData, uint flags, nuint extraInfo)
    {
        var injected = (flags & MouseInjectedFlag) != 0;

        // Souris synthétisée par Windows à partir d'un doigt ou d'un stylet : c'est une entrée physique,
        // même si Windows la marque comme injectée.
        if ((extraInfo & TouchSignatureMask) == TouchSignature)
        {
            Interlocked.Increment(ref injected ? ref Counters.TouchMouseInjectedBlocked : ref Counters.TouchMouseBlocked);
            return true;
        }

        if (injected)
        {
            if (extraInfo == ProbeTag)
            {
                Interlocked.Increment(ref Counters.MouseProbeSeen);
                return true;
            }

            Interlocked.Increment(ref message == NativeMethods.WM_MOUSEMOVE
                ? ref Counters.MouseMoveInjectedPassed
                : ref Counters.MouseActionInjectedPassed);
            return false;
        }

        if (ButtonOf(message, mouseData, out var isUp) is not 0 and var button)
        {
            return OnPhysicalButton(button, isUp, ref Counters.ButtonDownBlocked, ref Counters.ButtonUpBlocked);
        }

        Interlocked.Increment(ref message == NativeMethods.WM_MOUSEMOVE
            ? ref Counters.MouseMoveBlocked
            : ref Counters.WheelBlocked);
        return true;
    }

    private bool OnPhysicalButton(uint virtualKey, bool isUp, ref long downBlocked, ref long upBlocked)
    {
        if (!isUp)
        {
            _downBlocked[virtualKey] = true;
            Interlocked.Increment(ref downBlocked);
            return true;
        }

        // Windows croit la touche enfoncée si l'appui a eu lieu avant le verrou : laisser passer le relâchement,
        // sinon elle reste coincée. La répétition automatique ne doit pas masquer ce cas, d'où les deux tableaux.
        if (_heldAtLock[virtualKey] || !_downBlocked[virtualKey])
        {
            _heldAtLock[virtualKey] = false;
            _downBlocked[virtualKey] = false;
            Interlocked.Increment(ref Counters.HeldReleasePassed);
            return false;
        }

        _downBlocked[virtualKey] = false;
        Interlocked.Increment(ref upBlocked);
        return true;
    }

    /// <returns>Code virtuel du bouton (VK_LBUTTON...), ou 0 pour un déplacement ou une molette.</returns>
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

internal sealed class InputCounters
{
    public long KeyDownBlocked;
    public long KeyUpBlocked;
    public long KeyInjectedPassed;
    public long KeyboardProbeSeen;
    public long MouseMoveBlocked;
    public long ButtonDownBlocked;
    public long ButtonUpBlocked;
    public long WheelBlocked;
    public long TouchMouseBlocked;
    public long TouchMouseInjectedBlocked;
    public long MouseMoveInjectedPassed;
    public long MouseActionInjectedPassed;
    public long MouseProbeSeen;
    public long HeldReleasePassed;

    public string Summarize() =>
        $"hooks : clavier bloqué {Read(ref KeyDownBlocked)} appuis / {Read(ref KeyUpBlocked)} relâchements, "
        + $"boutons bloqués {Read(ref ButtonDownBlocked)} / {Read(ref ButtonUpBlocked)}, "
        + $"molette bloquée {Read(ref WheelBlocked)}, déplacements bloqués {Read(ref MouseMoveBlocked)}, "
        + $"souris issue du tactile bloquée {Read(ref TouchMouseBlocked)} (+{Read(ref TouchMouseInjectedBlocked)} marquée injectée) ; "
        + $"simulés passés : clavier {Read(ref KeyInjectedPassed)}, clics et molette {Read(ref MouseActionInjectedPassed)}, "
        + $"déplacements {Read(ref MouseMoveInjectedPassed)} ; relâchements d'avant verrou passés {Read(ref HeldReleasePassed)}";

    private static long Read(ref long counter) => Interlocked.Read(ref counter);
}
