using WinLock.Application.Guarding;
using Xunit;

namespace WinLock.Application.Tests.Guarding;

public class PulseTests
{
    private readonly List<Action> _first = [];
    private readonly List<Action> _second = [];
    private readonly Pulse _pulse;
    private int _answers;

    public PulseTests() => _pulse = new Pulse(
        [new Responder("first", _first.Add), new Responder("second", _second.Add)], () => _answers++);

    [Fact]
    public void ARoundEndsOnceEveryThreadHasAnswered()
    {
        _pulse.Ask();
        Assert.Equal(["first", "second"], _pulse.Silent);

        _second[0]();
        Assert.Equal(0, _answers);
        Assert.Equal(["first"], _pulse.Silent);

        _first[0]();
        Assert.Equal(1, _answers);
        Assert.Empty(_pulse.Silent);
    }

    [Fact]
    public void AnsweringTwiceDoesNotHideAFrozenThread()
    {
        _pulse.Ask();

        _first[0]();
        _first[0]();

        Assert.Equal(0, _answers);
        Assert.Equal(["second"], _pulse.Silent);
    }

    [Fact]
    public void RequestsDoNotPileUpInAFrozenThread()
    {
        _pulse.Ask();
        _first[0]();
        _pulse.Ask();
        _pulse.Ask();
        Assert.Single(_first);
        Assert.Single(_second);

        _second[0]();
        _pulse.Ask();
        Assert.Equal(2, _first.Count);
    }

    [Fact]
    public void AThreadThatCannotBeAskedDoesNotAnswer()
    {
        var pulse = new Pulse(
            [new Responder("gone", _ => throw new InvalidOperationException()), new Responder("alive", answer => answer())],
            () => _answers++);

        pulse.Ask();

        Assert.Equal(0, _answers);
        Assert.Equal(["gone"], pulse.Silent);
    }

    [Fact]
    public void ImmediateAnswersEndTheRoundAtOnce()
    {
        var pulse = new Pulse([new Responder("a", answer => answer()), new Responder("b", answer => answer())], () => _answers++);

        pulse.Ask();
        pulse.Ask();

        Assert.Equal(2, _answers);
    }

    [Fact]
    public void WithoutAnyThreadARoundEndsAtOnce()
    {
        new Pulse([], () => _answers++).Ask();

        Assert.Equal(1, _answers);
    }
}
