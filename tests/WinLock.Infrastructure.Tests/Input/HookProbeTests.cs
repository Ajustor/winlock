using WinLock.Infrastructure.Input;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Input;

/// <summary>The injections are replaced: no test installs a hook or injects an event.</summary>
public sealed class HookProbeTests : IDisposable
{
    private const uint Injected = 0x10 | 0x80;
    private const uint InjectedMouse = 0x01;
    private const uint Move = 0x0200;

    private readonly FakeTimeProvider _time = new();
    private readonly InputFilter _filter = new();
    private readonly FakeInjector _injector;
    private readonly List<string> _failures = [];
    private readonly HookProbe _probe;

    public HookProbeTests()
    {
        _injector = new FakeInjector(_filter);
        _probe = new HookProbe(_filter, _injector, _time, _failures.Add);
        _probe.Start();
    }

    public void Dispose() => _probe.Dispose();

    [Fact]
    public void HooksThatSeeTheProbesNeverFail()
    {
        Run(60);

        Assert.Empty(_failures);
        Assert.InRange(_injector.Keys, 10, 30);
        Assert.InRange(_injector.Moves, 10, 30);
    }

    [Theory]
    [InlineData(true, "keyboard")]
    [InlineData(false, "mouse")]
    public void ALostHookFailsOnceAfterThreeMisses(bool isKeyboard, string name)
    {
        Run(10);
        _injector.HasKeyboardHook = !isKeyboard;
        _injector.HasMouseHook = isKeyboard;

        Run(3);
        Assert.Empty(_failures);

        Run(3);
        Assert.Contains(name, Assert.Single(_failures), StringComparison.Ordinal);
        Run(10);
        Assert.Single(_failures);
    }

    [Fact]
    public void AnEventSeenDuringTheDoubtClearsIt()
    {
        _injector.HasMouseHook = false;
        Run(4);

        _filter.OnMouse(Move, 0, 0, 0);
        Run(4);

        Assert.Empty(_failures);
    }

    [Fact]
    public void NothingIsInjectedWhileTheDevicesAreInUse()
    {
        for (var i = 0; i < 30; i++)
        {
            _filter.OnMouse(Move, 0, InjectedMouse, 0);
            _filter.OnKeyboard(0x41, Injected, 0);
            Run(1);
        }

        Assert.Equal(0, _injector.Keys);
        Assert.Equal(0, _injector.Moves);
        Assert.Empty(_failures);
    }

    [Fact]
    public void TypingDoesNotHideALostMouseHook()
    {
        _injector.HasMouseHook = false;
        for (var i = 0; i < 10; i++)
        {
            _filter.OnKeyboard(0x41, Injected, 0);
            Run(1);
        }

        Assert.Contains("mouse", Assert.Single(_failures), StringComparison.Ordinal);
        Assert.Equal(0, _injector.Keys);
    }

    [Fact]
    public void NothingIsInjectedNorConcludedOnASecureDesktop()
    {
        _injector.HasKeyboardHook = _injector.HasMouseHook = false;
        Run(4);
        _injector.CanProbe = false;
        var keys = _injector.Keys;

        Run(30);

        Assert.Equal(keys, _injector.Keys);
        Assert.Empty(_failures);
    }

    [Fact]
    public void SleepIsNotAMiss()
    {
        Run(10);

        _time.Advance(TimeSpan.FromHours(8));
        Run(10);

        Assert.Empty(_failures);
    }

    [Fact]
    public void NothingHappensOnceStopped()
    {
        _injector.HasKeyboardHook = _injector.HasMouseHook = false;
        Run(4);
        var keys = _injector.Keys;

        _probe.Dispose();
        Run(10);

        Assert.Equal(keys, _injector.Keys);
        Assert.Empty(_failures);
    }

    [Theory]
    [InlineData(-3840, -3840, 6400)]
    [InlineData(-1, -3840, 6400)]
    [InlineData(2559, -3840, 6400)]
    [InlineData(1919, 0, 1920)]
    public void NeighbouringPixelsStayDistinctOnTheScaleOfWindows(int pixel, int origin, int length)
    {
        var normalized = ProbeInjector.Normalize(pixel, origin, length);

        Assert.InRange(normalized, 0, 65535);
        Assert.Equal(pixel - origin, (int)(normalized * (long)length / 65536));
    }

    private void Run(int checks)
    {
        for (var i = 0; i < checks; i++)
        {
            _time.Advance(HookProbe.CheckPeriod);
        }
    }

    private sealed class FakeInjector(InputFilter filter) : IProbeInjector
    {
        public bool CanProbe { get; set; } = true;

        public bool HasKeyboardHook { get; set; } = true;

        public bool HasMouseHook { get; set; } = true;

        public int Keys { get; private set; }

        public int Moves { get; private set; }

        public void InjectKey()
        {
            Keys++;
            if (HasKeyboardHook)
            {
                Assert.True(filter.OnKeyboard(0xE8, Injected, filter.ProbeTag));
            }
        }

        public void InjectMove()
        {
            Moves++;
            if (HasMouseHook)
            {
                Assert.True(filter.OnMouse(Move, 0, InjectedMouse, filter.ProbeTag));
            }
        }
    }
}
