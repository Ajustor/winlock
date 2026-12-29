using WinLock.Infrastructure.Input;
using Xunit;

namespace WinLock.Infrastructure.Tests.Input;

/// <summary>Decisions only: no test installs a hook or injects an event.</summary>
public class InputFilterTests
{
    private const uint Down = 0;
    private const uint Up = 0x80;
    private const uint Injected = 0x10;
    private const uint InjectedMouse = 0x01;
    private const uint KeyA = 0x41;

    private const uint Move = 0x0200;
    private const uint LeftDown = 0x0201;
    private const uint LeftUp = 0x0202;
    private const uint Wheel = 0x020A;
    private const uint HorizontalWheel = 0x020E;

    private readonly InputFilter _filter = new();

    [Fact]
    public void PhysicalKeysAreBlocked()
    {
        Assert.True(_filter.OnKeyboard(KeyA, Down, 0));
        Assert.True(_filter.OnKeyboard(KeyA, Down, 0));
        Assert.True(_filter.OnKeyboard(KeyA, Up, 0));

        Assert.Equal(2, _filter.Counters.KeysBlocked);
    }

    [Theory]
    [InlineData(Injected)]
    [InlineData(Injected | Up)]
    [InlineData(Injected | 0x02)]
    public void SimulatedKeysPass(uint flags)
    {
        Assert.False(_filter.OnKeyboard(KeyA, flags, 0));
        Assert.Equal(1, _filter.Counters.InjectedPassed);
        Assert.Equal(0, _filter.Counters.KeysBlocked);
    }

    [Theory]
    [InlineData(0x0200u, 0u)]
    [InlineData(0x0201u, 0u)]
    [InlineData(0x0204u, 0u)]
    [InlineData(0x0207u, 0u)]
    [InlineData(0x020Bu, 0x00010000u)]
    [InlineData(0x020Bu, 0x00020000u)]
    [InlineData(0x020Au, 0x00780000u)]
    [InlineData(0x020Eu, 0x00780000u)]
    public void PhysicalMouseIsBlockedAndSimulatedMousePasses(uint message, uint data)
    {
        Assert.True(_filter.OnMouse(message, data, 0, 0));
        Assert.False(_filter.OnMouse(message, data, InjectedMouse, 0));
        Assert.False(_filter.OnMouse(message, data, InjectedMouse | 0x02, 0));
    }

    [Theory]
    [InlineData(0xFF515700ul)]
    [InlineData(0xFF515780ul)]
    [InlineData(0xFFFFFFFFFF515781ul)]
    public void MouseFromTouchIsBlockedEvenIfMarkedInjected(ulong extraInfo)
    {
        foreach (var message in (uint[])[Move, LeftDown, LeftUp, Wheel])
        {
            Assert.True(_filter.OnMouse(message, 0, InjectedMouse, (nuint)extraInfo));
        }

        Assert.Equal(4, _filter.Counters.TouchBlocked);
    }

    [Fact]
    public void OtherExtraInformationIsNotTakenForTouch() =>
        Assert.False(_filter.OnMouse(LeftDown, 0, InjectedMouse, 0x12515700));

    [Fact]
    public void KeyHeldBeforeTheLockIsReleasedOnceDespiteAutoRepeat()
    {
        _filter.MarkHeld((int)KeyA);

        Assert.True(_filter.OnKeyboard(KeyA, Down, 0));
        Assert.True(_filter.OnKeyboard(KeyA, Down, 0));
        Assert.False(_filter.OnKeyboard(KeyA, Up, 0));

        Assert.True(_filter.OnKeyboard(KeyA, Down, 0));
        Assert.True(_filter.OnKeyboard(KeyA, Up, 0));
        Assert.Equal(1, _filter.Counters.HeldReleasesPassed);
    }

    [Fact]
    public void KeysOfTheShortcutAreReleased()
    {
        // Left Ctrl, left Alt, left Shift and L, with their generic codes.
        int[] shortcut = [0x11, 0x12, 0x10, 0xA2, 0xA4, 0xA0, 0x4C];
        Array.ForEach(shortcut, _filter.MarkHeld);

        foreach (var key in (uint[])[0x4C, 0xA0, 0xA4, 0xA2])
        {
            Assert.False(_filter.OnKeyboard(key, Up, 0));
        }
    }

    [Fact]
    public void ReleaseOfAKeyNeverSeenDownPasses() => Assert.False(_filter.OnKeyboard(KeyA, Up, 0));

    [Theory]
    [InlineData(0ul)]
    [InlineData(0xFF515780ul)]
    public void ButtonHeldBeforeTheLockIsReleased(ulong extraInfo)
    {
        _filter.MarkHeld(0x01);

        Assert.False(_filter.OnMouse(LeftUp, 0, 0, (nuint)extraInfo));
        Assert.True(_filter.OnMouse(LeftDown, 0, 0, (nuint)extraInfo));
        Assert.True(_filter.OnMouse(LeftUp, 0, 0, (nuint)extraInfo));
    }

    [Fact]
    public void ExtraButtonsAreTrackedSeparately()
    {
        _filter.MarkHeld(0x05);

        Assert.True(_filter.OnMouse(0x020B, 0x00020000, 0, 0));
        Assert.True(_filter.OnMouse(0x020C, 0x00020000, 0, 0));
        Assert.False(_filter.OnMouse(0x020C, 0x00010000, 0, 0));
    }

    [Fact]
    public void ProbesAreDroppedAndNotCountedAsSimulatedInput()
    {
        Assert.True(_filter.OnKeyboard(0xE8, Injected | Up, _filter.ProbeTag));
        Assert.True(_filter.OnMouse(Move, 0, InjectedMouse, _filter.ProbeTag));

        Assert.Equal(1, _filter.Counters.KeyboardEvents);
        Assert.Equal(1, _filter.Counters.MouseEvents);
        Assert.Equal(new InputCounters().Summarize(), _filter.Counters.Summarize());
    }

    [Fact]
    public void AnotherTagIsOrdinarySimulatedInput()
    {
        Assert.False(_filter.OnKeyboard(0xE8, Injected | Up, _filter.ProbeTag + 1));
        Assert.False(_filter.OnMouse(Move, 0, InjectedMouse, _filter.ProbeTag + 1));

        Assert.Equal(2, _filter.Counters.InjectedPassed);
    }

    [Fact]
    public void ThePhysicalInputIsBlockedWhateverItsTag()
    {
        Assert.True(_filter.OnKeyboard(KeyA, Down, _filter.ProbeTag));
        Assert.True(_filter.OnMouse(LeftDown, 0, 0, _filter.ProbeTag));

        Assert.Equal(1, _filter.Counters.KeysBlocked);
        Assert.Equal(1, _filter.Counters.ClicksBlocked);
    }

    [Fact]
    public void UnknownKeyCodesDoNotThrow()
    {
        Assert.True(_filter.OnKeyboard(uint.MaxValue, Down, 0));
        Assert.True(_filter.OnKeyboard(uint.MaxValue, Up, 0));
    }

    [Fact]
    public void SummaryContainsOnlyTotals()
    {
        _filter.OnKeyboard(KeyA, Down, 0);
        _filter.OnMouse(LeftDown, 0, 0, 0);
        _filter.OnMouse(Wheel, 0, 0, 0);
        _filter.OnMouse(HorizontalWheel, 0, 0, 0);

        Assert.Equal(
            "Physical input blocked: 1 key presses, 1 clicks, 2 wheel steps, 0 moves, of which 0 mouse events from touch. "
            + "Passed: 0 simulated events, 0 releases of keys held before the lock.",
            _filter.Counters.Summarize());
    }
}
