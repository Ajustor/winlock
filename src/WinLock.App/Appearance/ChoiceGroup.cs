namespace WinLock.App.Appearance;

/// <summary>Exclusive choices side by side: arrow keys go from one to the next.</summary>
internal sealed class ChoiceGroup<T> : FlowLayoutPanel
    where T : struct
{
    private readonly List<(ChoiceButton Button, T Value)> _choices = [];
    private bool _isShowing;

    /// <param name="name">Read before the choice by a screen reader.</param>
    /// <param name="choices">In order.</param>
    /// <param name="look">Of every button.</param>
    /// <param name="size">Of every button, at 100 % scale. With a text, only the smallest one.</param>
    /// <param name="toColor">For swatches.</param>
    public ChoiceGroup(
        string name, IEnumerable<(string Name, T Value)> choices, ChoiceLook look, Size size, Func<T, Color>? toColor = null)
    {
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Grouping;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = Padding.Empty;
        foreach (var (choiceName, value) in choices)
        {
            var button = new ChoiceButton(look)
            {
                AccessibleName = choiceName,
                AutoSize = look == ChoiceLook.Text,
                Margin = new Padding(0, 0, 6, 4),
                MinimumSize = size,
                Padding = look == ChoiceLook.Text ? new Padding(8, 0, 8, 0) : Padding.Empty,
                Size = size,
                Text = look == ChoiceLook.Text ? choiceName : "",
            };
            if (toColor is not null)
            {
                button.BackColor = toColor(value);
            }

            button.CheckedChanged += (_, _) =>
            {
                if (button.Checked && !_isShowing)
                {
                    Chosen?.Invoke(value);
                }
            };
            _choices.Add((button, value));
            Controls.Add(button);
        }
    }

    /// <summary>By the user only.</summary>
    public event Action<T>? Chosen;

    /// <summary>Presses the button of this value, if there is one.</summary>
    public void Show(T value)
    {
        _isShowing = true;
        try
        {
            foreach (var (button, choice) in _choices)
            {
                button.Checked = EqualityComparer<T>.Default.Equals(choice, value);
            }

            // Without any choice in effect, the keyboard must still reach the group.
            if (!_choices.Exists(choice => choice.Button.Checked))
            {
                _choices[0].Button.TabStop = true;
            }
        }
        finally
        {
            _isShowing = false;
        }
    }
}
