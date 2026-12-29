using WinLock.Application.Locking;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Pairing;

/// <summary>
/// Links the pairing window displayed to the user with the pairing requests. Except for
/// <see cref="Ask"/> and the questions, used from the thread of the interface.
/// </summary>
internal sealed class PairingDialog : IPairingPrompt, IDisposable
{
    private readonly UiThread _ui;
    private readonly LockController _controller;
    private readonly PairingWindow _window;
    private readonly IPairingStore _store;
    private readonly IPhoneTransport _transport;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private PairingForm? _form;
    private Question? _question;

    /// <param name="ui">Thread of the interface.</param>
    /// <param name="controller">Opens the pairing window, and closes it when the PC locks.</param>
    /// <param name="window">Period during which a phone may be paired.</param>
    /// <param name="store">Phone that would be replaced.</param>
    /// <param name="transport">State of Bluetooth.</param>
    public PairingDialog(
        UiThread ui,
        LockController controller,
        PairingWindow window,
        IPairingStore store,
        IPhoneTransport transport)
    {
        _ui = ui;
        _controller = controller;
        _window = window;
        _store = store;
        _transport = transport;
        _timer.Tick += (_, _) => OnTick();
    }

    /// <summary>A phone was paired.</summary>
    public event Action? Paired;

    /// <summary>Starts a pairing, or brings back the one in progress. Does nothing if the PC is locked.</summary>
    public async Task OpenAsync()
    {
        if (_form is { IsPending: true })
        {
            _form.Activate();
            return;
        }

        _form?.Close();

        // Before the opening: a quick phone could otherwise ask before there is a window to show it.
        var form = new PairingForm(DescribeReplacedPhone());
        form.FormClosed += (_, _) => OnClosed(form);
        _form = form;
        if (!await _controller.OpenPairingAsync())
        {
            _form = null;
            form.Dispose();
        }
        else if (!form.IsDisposed)
        {
            OnTick();
            _timer.Start();
            form.Show();
        }
    }

    public IPairingQuestion Ask(string code, string phoneName)
    {
        var question = new Question(this);
        _ui.Post(() => Show(question, code, phoneName));
        return question;
    }

    public void Dispose()
    {
        _form?.Dispose();
        _timer.Dispose();
    }

    private void Show(Question question, string code, string phoneName)
    {
        if (_form is null)
        {
            question.Reply(false);
            return;
        }

        _question = question;
        _form.ShowQuestion(code, phoneName, question.Reply);
    }

    private void OnFinished(Question question, PairingOutcome? outcome)
    {
        if (outcome == PairingOutcome.Paired)
        {
            Paired?.Invoke();
        }

        if (_form is null)
        {
            // Closed by the user, whose refusal may have come after the phone had left.
            _window.Close();
        }
        else if (question == _question)
        {
            _question = null;
            if (outcome is { } end)
            {
                _form.ShowEnd(end);
            }
            else
            {
                _form.ShowWaiting(interrupted: true);
                OnTick();
            }
        }
    }

    private void OnTick()
    {
        if (_form is not { } form)
        {
            return;
        }

        if (_controller.State != LockState.Unlocked)
        {
            // At the next tick if it is not displayed yet: closing it now would raise no event.
            if (form.Visible)
            {
                form.Close();
            }
        }
        else if (form.IsPending)
        {
            var remaining = _window.Remaining;
            if (remaining > TimeSpan.Zero)
            {
                form.Refresh(remaining, _transport.State);
            }
            else
            {
                form.ShowEnd(PairingOutcome.WindowClosed);
            }
        }
    }

    private void OnClosed(PairingForm form)
    {
        if (_form != form)
        {
            return;
        }

        _timer.Stop();
        _form = null;

        // During a question, the refusal closes the window: closing it here would hide the reason
        // from the phone.
        if (_question is null)
        {
            _window.Close();
        }

        _question = null;
    }

    private string? DescribeReplacedPhone()
    {
        try
        {
            return _store.Load().Phone is { } phone ? PairingText.Replaced(phone.Name) : null;
        }
        catch (PairingStoreException)
        {
            // The pairing will fail when saving, and say so.
            return null;
        }
    }

    private sealed class Question(PairingDialog owner) : IPairingQuestion
    {
        private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> Answer => _answer.Task;

        public void Reply(bool accepted) => _answer.TrySetResult(accepted);

        public void Finish(PairingOutcome? outcome) => owner._ui.Post(() => owner.OnFinished(this, outcome));
    }
}
