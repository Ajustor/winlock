using System.Threading.Channels;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;

namespace WinLock.Application.Tests.Fakes;

/// <summary>The test plays the PC user.</summary>
internal sealed class FakePairingPrompt : IPairingPrompt
{
    private readonly Channel<Question> _questions = Channel.CreateUnbounded<Question>();

    public IPairingQuestion Ask(string code, string phoneName)
    {
        var question = new Question(code, phoneName);
        _questions.Writer.TryWrite(question);
        return question;
    }

    public async Task<Question> NextAsync() =>
        await _questions.Reader.ReadAsync().AsTask().WaitAsync(FakePhone.Patience);

    public bool WasAsked => _questions.Reader.TryPeek(out _);

    internal sealed class Question(string code, string phoneName) : IPairingQuestion
    {
        private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<PairingOutcome?> _finished =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Code { get; } = code;

        public string PhoneName { get; } = phoneName;

        Task<bool> IPairingQuestion.Answer => _answer.Task;

        public void Answer(bool accepted) => _answer.SetResult(accepted);

        /// <summary>Fails if the question is finished twice.</summary>
        public void Finish(PairingOutcome? outcome) => _finished.SetResult(outcome);

        public Task<PairingOutcome?> FinishedAsync() => _finished.Task.WaitAsync(FakePhone.Patience);
    }
}
