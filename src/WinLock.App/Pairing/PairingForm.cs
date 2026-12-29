using WinLock.Application.Pairing;
using WinLock.Application.Ports;

namespace WinLock.App.Pairing;

/// <summary>
/// Small window that follows one pairing: instruction, then code, then outcome. It never accepts by
/// itself, and no stray key can: the acceptance button is never focused unless the user moves to it.
/// </summary>
internal sealed class PairingForm : Form
{
    // At 96 DPI: WinForms scales them.
    private const int ContentWidth = 400;
    private const int Gap = 12;

    private readonly Label _message = CreateLabel();
    private readonly Label _phone = CreateLabel();
    private readonly TextBox _code = new()
    {
        AccessibleDescription = PairingText.Question,
        AccessibleName = PairingText.CodeName,
        BorderStyle = BorderStyle.None,
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 0, 0, Gap),
        ReadOnly = true,
        TextAlign = HorizontalAlignment.Center,
    };

    private readonly Label _question = CreateLabel();
    private readonly Label _notice = CreateLabel();
    private readonly Label _remaining = CreateLabel();
    private readonly Button _accept = CreateButton(PairingText.Accept);
    private readonly Button _dismiss = CreateButton(PairingText.Cancel);
    private readonly Font _codeFont;
    private readonly string? _replaced;
    private string? _interrupted;
    private Action<bool>? _answer;

    /// <param name="replaced">Sentence about the phone already paired, or null.</param>
    public PairingForm(string? replaced)
    {
        _replaced = replaced;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? DefaultFont;
        _codeFont = new Font(Font.FontFamily, 36);
        _code.Font = _codeFont;

        Text = PairingText.Title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(Gap);

        // No AcceptButton. Escape refuses or closes, which is always safe.
        CancelButton = _dismiss;
        _accept.Click += (_, _) => Answer(accepted: true);
        _dismiss.Click += (_, _) => OnDismiss();

        // The refusal takes the place of "Annuler": a click made too late never accepts.
        var buttons = new FlowLayoutPanel
        {
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = Padding.Empty,
            WrapContents = false,
        };
        buttons.Controls.AddRange([_dismiss, _accept]);

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ContentWidth));
        layout.Controls.AddRange([_message, _phone, _code, _question, _notice, _remaining, buttons]);
        Controls.Add(layout);
        ResumeLayout(performLayout: true);
        ShowWaiting(interrupted: false);
    }

    /// <summary>Whether the remaining time still matters.</summary>
    public bool IsPending { get; private set; }

    /// <summary>Waits for a phone.</summary>
    /// <param name="interrupted">A question was displayed, but its phone has left.</param>
    public void ShowWaiting(bool interrupted)
    {
        _interrupted = interrupted ? PairingText.Interrupted : null;
        _answer = null;
        IsPending = true;
        Arrange(PairingText.Waiting, isQuestion: false, PairingText.Cancel);
    }

    /// <param name="code">6 digits.</param>
    /// <param name="phoneName">Untrusted.</param>
    /// <param name="answer">Called at most once.</param>
    public void ShowQuestion(string code, string phoneName, Action<bool> answer)
    {
        _answer = answer;
        IsPending = true;
        _phone.Text = PairingText.Phone(phoneName);
        _code.Text = PairingText.Code(code);
        _question.Text = PairingText.Question;
        SetText(_notice, null);
        Arrange(message: null, isQuestion: true, PairingText.Refuse);
        _accept.Enabled = true;

        // Not on a button: a key typed for another window must not answer.
        ActiveControl = _code;
        _code.Select(0, 0);
        Activate();
    }

    public void ShowEnd(PairingOutcome outcome)
    {
        _answer = null;
        IsPending = false;
        SetText(_notice, null);
        SetText(_remaining, null);
        var message = PairingText.End(outcome);
        Arrange(message, isQuestion: false, PairingText.Close);
        _dismiss.AccessibleDescription = message;
        ActiveControl = _dismiss;
    }

    /// <summary>Only while <see cref="IsPending"/>.</summary>
    public void Refresh(TimeSpan remaining, PhoneTransportState transport)
    {
        SetText(_remaining, PairingText.Remaining(remaining));
        if (_answer is null)
        {
            var lines = new[] { PairingText.Problem(transport), _interrupted, _replaced }.Where(line => line is not null);
            SetText(_notice, string.Join("\n\n", lines));
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // Closing during the question refuses, so that the phone is told at once.
        Interlocked.Exchange(ref _answer, null)?.Invoke(false);
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _codeFont.Dispose();
        }
    }

    /// <summary>The phone name is displayed: no character of a text may have a special meaning.</summary>
    private static Label CreateLabel() => new()
    {
        AutoSize = true,
        Margin = new Padding(0, 0, 0, Gap),
        MaximumSize = new Size(ContentWidth, 0),
        UseMnemonic = false,
    };

    private static Button CreateButton(string text) => new()
    {
        AutoSize = true,
        Margin = new Padding(8, 0, 0, 0),
        MinimumSize = new Size(88, 28),
        Text = text,
        UseMnemonic = false,
    };

    private static void SetText(Label label, string? text)
    {
        // A line never ends with an opening quotation mark.
        text = (text ?? "").Replace("« ", "«\u00A0", StringComparison.Ordinal)
            .Replace(" »", "\u00A0»", StringComparison.Ordinal);

        // Only when needed: a screen reader may be reading it.
        if (label.Text != text)
        {
            label.Text = text;
        }

        label.Visible = text.Length > 0;
    }

    private void Arrange(string? message, bool isQuestion, string dismiss)
    {
        SuspendLayout();
        SetText(_message, message);
        _phone.Visible = isQuestion;
        _code.Visible = isQuestion;
        _question.Visible = isQuestion;
        _accept.Visible = isQuestion;
        _dismiss.Text = dismiss;
        _dismiss.Enabled = true;
        ResumeLayout(performLayout: true);
    }

    private void OnDismiss()
    {
        if (_answer is null)
        {
            Close();
        }
        else
        {
            Answer(accepted: false);
        }
    }

    /// <summary>The outcome follows shortly: only the request knows whether it could be saved.</summary>
    private void Answer(bool accepted)
    {
        var answer = _answer;
        _answer = null;
        IsPending = false;
        _accept.Enabled = false;
        _dismiss.Enabled = false;
        answer?.Invoke(accepted);
    }
}
