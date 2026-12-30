using Xunit;

namespace WinLock.Domain.Tests;

public class ScreenMessageTests
{
    public static TheoryData<string> Anything =>
    [
        "",
        "   \r\n ",
        "Je reviens vite.",
        new string('a', 500),
        new string('\n', 500),
        "a\r\nb\rc\nd\u2028e\u2029f\u0085g",
        string.Concat(Enumerable.Repeat("👩‍💻", 60)),
        "é" + new string('\u0301', 300),
        "\uD83D seul \uDC4D",
        new string('a', 119) + "👍",
        "\u0001 \n\n\n\n\n a \u202E b",
        new string(' ', 119) + "a" + new string(' ', 119) + "b",
    ];

    [Theory]
    [MemberData(nameof(Anything))]
    public void TheResultKeepsTheLimitsAndNeedsNoMoreCleaning(string text)
    {
        var message = ScreenMessage.Clean(text);

        Assert.True(message.Length <= ScreenMessage.MaxLength);
        Assert.True(message.Split('\n').Length <= ScreenMessage.MaxLines);
        Assert.DoesNotContain(message, character => char.IsControl(character) && character != '\n');
        Assert.Equal(message, ScreenMessage.Clean(message));
        Assert.True((LockScreenSettings.Black with { Message = message }).IsValid);
    }

    [Fact]
    public void AnOrdinaryMessageIsNotChanged() =>
        Assert.Equal(LockScreenSettings.Note.Message, ScreenMessage.Clean(LockScreenSettings.Note.Message));

    [Fact]
    public void ALineBreakOfWindowsCountsOnce()
    {
        var message = ScreenMessage.Clean(new string('a', 60) + "\r\n" + new string('b', 59));

        Assert.Equal(120, message.Length);
        Assert.EndsWith("b", message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLinesInExcessGoOnTheLastOne() =>
        Assert.Equal("a\nb\nc\nd e f", ScreenMessage.Clean("a\nb\nc\nd\ne\nf"));

    [Fact]
    public void AnEmojiIsKeptWholeOrNotAtAll()
    {
        Assert.Equal(new string('a', 118) + "👍", ScreenMessage.Clean(new string('a', 118) + "👍"));
        Assert.Equal(new string('a', 119), ScreenMessage.Clean(new string('a', 119) + "👍"));
        Assert.Equal(new string('a', 117), ScreenMessage.Clean(new string('a', 117) + "👩‍💻"));
    }

    [Fact]
    public void WhatCannotBeDisplayedIsDropped() =>
        Assert.Equal("a bc👍🏽", ScreenMessage.Clean("a\tb\0\u202Ec\uD83D👍🏽"));
}
