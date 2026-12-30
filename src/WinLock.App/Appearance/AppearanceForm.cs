using System.Runtime.InteropServices;
using WinLock.App.Overlay;
using WinLock.Application.Appearance;
using WinLock.Application.Ports;
using WinLock.Domain;

namespace WinLock.App.Appearance;

/// <summary>
/// Choice of the lock screen. Every change goes through <see cref="Apply"/>, which shows it everywhere.
/// Nothing slow runs on this thread, which is also that of the black windows.
/// </summary>
internal sealed class AppearanceForm : Form
{
    // At 96 DPI: WinForms scales them, except those of the previews.
    private const int LeftWidth = 560;
    private const int RightWidth = 380;
    private const int Gap = 12;
    private static readonly Size TextButton = new(0, 32);
    private static readonly Size SwatchButton = new(40, 40);
    private static readonly Size PlaceButton = new(52, 34);
    private static readonly Size LargestPreview = new(LeftWidth, 400);
    private static readonly Size LargestSmallPreview = new(180, 180);

    private readonly Func<SavedLockScreen, Task<bool>> _saveAsync;
    private readonly PictureQuestion _pictureQuestion = new();

    private readonly PreviewBox _preview = new(isPrimary: true)
    {
        AccessibleName = AppearanceText.Preview, Margin = new Padding(0, 0, 0, 8),
    };

    private readonly PreviewBox _otherPreview = new(isPrimary: false)
    {
        AccessibleName = AppearanceText.OtherMonitors, Margin = new Padding(0, 0, 16, 0),
    };

    private readonly Label _note = CreateLabel("");
    private readonly List<(ModelButton Button, LockScreenSettings Settings)> _models = [];

    private readonly ChoiceGroup<OtherMonitors> _otherMonitors =
        new(AppearanceText.OtherMonitors, AppearanceText.OtherMonitorsChoices, ChoiceLook.Text, TextButton);

    private readonly ChoiceGroup<LockScreenBackground> _background =
        new(AppearanceText.BackgroundKind, AppearanceText.Backgrounds, ChoiceLook.Text, TextButton);

    private readonly ChoiceGroup<Rgb> _backColors =
        new(AppearanceText.BackColor, AppearanceText.BackColors, ChoiceLook.Swatch, SwatchButton, ToColor);

    private readonly ChoiceGroup<Rgb> _textColors =
        new(AppearanceText.TextColor, AppearanceText.TextColors, ChoiceLook.Swatch, SwatchButton, ToColor);

    private readonly ChoiceGroup<ClockSize> _clockSizes =
        new(AppearanceText.ClockSize, AppearanceText.ClockSizes, ChoiceLook.Text, TextButton);

    private readonly ChoiceGroup<TextPosition> _positions =
        new(AppearanceText.Position, AppearanceText.Positions, ChoiceLook.Place, PlaceButton);

    private readonly Button _otherBackColor = CreateButton(AppearanceText.OtherColor, AppearanceText.OtherBackColor);
    private readonly Button _otherTextColor = CreateButton(AppearanceText.OtherColor, AppearanceText.OtherTextColor);
    private readonly Button _choosePicture = CreateButton(AppearanceText.ChoosePicture);
    private readonly Label _pictureState = CreateLabel(AppearanceText.NoPicture);
    private readonly Label _darkeningLabel = CreateLabel("");
    private readonly TrackBar _darkening = new()
    {
        AutoSize = false,
        LargeChange = 2,
        Margin = Padding.Empty,
        Maximum = LockScreenSettings.MaxDarkening / LockScreenSettings.DarkeningStep,
        Size = new Size(RightWidth, 32),
        TickStyle = TickStyle.None,
    };

    private readonly TextBox _message = new()
    {
        AcceptsReturn = true,
        AccessibleName = AppearanceText.Message,
        AccessibleDescription = AppearanceText.MessageHelp,
        Margin = new Padding(0, 0, 0, 4),
        MaxLength = ScreenMessage.MaxLength,
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        Size = new Size(RightWidth, 56),
    };

    private readonly CheckBox _showTime = CreateCheckBox(AppearanceText.ShowTime);
    private readonly CheckBox _showDate = CreateCheckBox(AppearanceText.ShowDate);
    private readonly Button _reset = CreateButton(AppearanceText.Reset);
    private readonly Button _cancel = CreateButton(AppearanceText.Cancel);
    private readonly Button _save = CreateButton(AppearanceText.Save);
    private readonly FlowLayoutPanel _colorChoices;
    private readonly FlowLayoutPanel _pictureChoices;
    private readonly Panel _scroller = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _content;
    private readonly TableLayoutPanel _footer;
    private readonly Font _titleFont;

    private LockScreenSettings _settings = LockScreenSettings.Black;
    private ReadOnlyMemory<byte> _picture;
    private Frames? _frames;
    private int _framesRequest;
    private MonitorArea _monitor;
    private int _minute;
    private bool _isShowing;
    private bool _isBusy;

    /// <param name="current">Choices to start from.</param>
    /// <param name="monitor">Primary monitor.</param>
    /// <param name="saveAsync">Returns false if nothing was saved. Continues on this thread.</param>
    public AppearanceForm(SavedLockScreen current, MonitorArea monitor, Func<SavedLockScreen, Task<bool>> saveAsync)
    {
        _saveAsync = saveAsync;
        _monitor = monitor;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? DefaultFont;
        _titleFont = new Font(Font, FontStyle.Bold);

        Text = AppearanceText.Title;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ShowIcon = false;
        StartPosition = FormStartPosition.CenterScreen;

        _colorChoices = CreateRow(_backColors, _otherBackColor);
        _pictureChoices = CreateColumn(
            CreateLabel(AppearanceText.Picture), CreateRow(_choosePicture, _pictureState), _darkeningLabel, _darkening);
        _positions.MaximumSize = new Size((PlaceButton.Width + 6) * 3, 0);

        _content = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Location = Point.Empty,
            Padding = new Padding(Gap + 4, Gap, Gap + 4, 0),
        };
        _content.Controls.Add(CreateLeftColumn(), 0, 0);
        _content.Controls.Add(CreateRightColumn(), 1, 0);

        _footer = CreateFooter();
        _scroller.Controls.Add(_content);
        Controls.Add(_scroller);
        Controls.Add(_footer);

        // Enter writes a new line in the message, and saves from anywhere else.
        AcceptButton = _save;
        CancelButton = _cancel;
        Subscribe();
        ResumeLayout(performLayout: true);

        _picture = current.Picture;
        FitPreviews();
        Apply(current.Settings);
        _ = LoadFramesAsync();
    }

    /// <summary>Reductions of the picture, not darkened yet: the slider then costs almost nothing.</summary>
    private sealed record Frames(PixelImage Preview, PixelImage OtherPreview, PixelImage Sample);

    /// <summary>Follows the clock and the primary monitor. To call from time to time.</summary>
    public void Refresh(MonitorArea monitor)
    {
        if (monitor != _monitor)
        {
            _monitor = monitor;
            FitPreviews();
            FitToScreen();
            ShowPreviews();
            _ = LoadFramesAsync();
        }

        if (DateTime.Now.Minute != _minute)
        {
            _minute = DateTime.Now.Minute;
            _preview.Invalidate();
        }
    }

    /// <summary>Closes the dialog boxes that this window has opened.</summary>
    public void CancelQuestions()
    {
        _pictureQuestion.Cancel();
        PictureQuestion.Close(NativeMethods.GetCurrentThreadId(), Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _pictureQuestion.Cancel();
        base.OnFormClosed(e);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToScreen();
        CenterToScreen();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        FitPreviews();
        FitToScreen();
        ShowPreviews();
        _ = LoadFramesAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _titleFont.Dispose();
            _otherBackColor.Image?.Dispose();
            _otherTextColor.Image?.Dispose();
        }
    }

    private static Color ToColor(Rgb color) => Color.FromArgb(color.Red, color.Green, color.Blue);

    private static Label CreateLabel(string text) => new()
    {
        AutoSize = true,
        Margin = new Padding(0, 0, 0, 6),
        Text = text,
        UseMnemonic = false,
    };

    private static Button CreateButton(string text, string? accessibleName = null) => new()
    {
        AccessibleName = accessibleName ?? text,
        AutoSize = true,
        Margin = new Padding(0, 0, 8, 4),
        MinimumSize = new Size(88, 32),
        Text = text,
        TextImageRelation = TextImageRelation.ImageBeforeText,
        UseMnemonic = false,
    };

    private static CheckBox CreateCheckBox(string text) => new()
    {
        AutoSize = true, Margin = new Padding(0, 0, 24, 8), Text = text, UseMnemonic = false,
    };

    private static FlowLayoutPanel CreateRow(params Control[] controls) => CreatePanel(FlowDirection.LeftToRight, controls);

    private static FlowLayoutPanel CreateColumn(params Control[] controls) => CreatePanel(FlowDirection.TopDown, controls);

    private static FlowLayoutPanel CreatePanel(FlowDirection direction, Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = direction,
            Margin = Padding.Empty,
            WrapContents = false,
        };
        foreach (var control in controls.Where(control => direction == FlowDirection.LeftToRight && control is Label or CheckBox))
        {
            control.Anchor = AnchorStyles.Left;
        }

        panel.Controls.AddRange(controls);
        return panel;
    }

    /// <summary>Largest size of these proportions.</summary>
    private static Size Fit(Size monitor, Size limit)
    {
        var ratio = Math.Min((double)limit.Width / monitor.Width, (double)limit.Height / monitor.Height);
        return new Size(Math.Max(1, (int)(monitor.Width * ratio)), Math.Max(1, (int)(monitor.Height * ratio)));
    }

    private Label CreateTitle(string text, bool isFirst = false)
    {
        var title = CreateLabel(text);
        title.Font = _titleFont;
        title.Margin = new Padding(0, isFirst ? 0 : Gap, 0, 6);
        return title;
    }

    private FlowLayoutPanel CreateLeftColumn()
    {
        var models = CreateRow();
        models.AccessibleName = AppearanceText.Models;
        models.AccessibleRole = AccessibleRole.Grouping;
        foreach (var (name, settings) in AppearanceText.AllModels)
        {
            var button = new ModelButton
            {
                AutoSize = true,
                Margin = new Padding(0, 0, 6, 4),
                MinimumSize = TextButton,
                Text = name,
            };
            button.Click += (_, _) => OnModel(settings);
            _models.Add((button, settings));
            models.Controls.Add(button);
        }

        var column = CreateColumn(
            CreateTitle(AppearanceText.Preview, isFirst: true),
            _preview,
            _note,
            CreateRow(_otherPreview, CreateColumn(CreateTitle(AppearanceText.OtherMonitors, isFirst: true), _otherMonitors)),
            CreateTitle(AppearanceText.Models),
            models);
        column.Margin = new Padding(0, 0, Gap * 2, 0);
        _note.Margin = new Padding(0, 0, 0, Gap);
        _note.LiveSetting = System.Windows.Forms.Automation.AutomationLiveSetting.Polite;
        return column;
    }

    private FlowLayoutPanel CreateRightColumn()
    {
        var help = CreateLabel(AppearanceText.MessageHelp);
        help.MaximumSize = new Size(RightWidth, 0);
        return CreateColumn(
            CreateTitle(AppearanceText.Background, isFirst: true),
            _background,
            _colorChoices,
            _pictureChoices,
            CreateTitle(AppearanceText.TextColor),
            CreateRow(_textColors, _otherTextColor),
            CreateTitle(AppearanceText.Message),
            _message,
            help,
            CreateTitle(AppearanceText.Clock),
            CreateRow(_showTime, _showDate),
            _clockSizes,
            CreateTitle(AppearanceText.Position),
            _positions);
    }

    private TableLayoutPanel CreateFooter()
    {
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            Dock = DockStyle.Bottom,
            Padding = new Padding(Gap + 4, Gap, Gap + 4, Gap - 4),
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _save.Margin = new Padding(0, 0, 0, 4);
        footer.Controls.AddRange([_reset, _cancel, _save]);
        return footer;
    }

    private void Subscribe()
    {
        _otherMonitors.Chosen += value => Apply(_settings with { OtherMonitors = value });
        _background.Chosen += value => Apply(_settings with { Background = value });
        _backColors.Chosen += value => Apply(_settings with { BackColor = value });
        _textColors.Chosen += value => Apply(_settings with { TextColor = value });
        _clockSizes.Chosen += value => Apply(_settings with { ClockSize = value });
        _positions.Chosen += value => Apply(_settings with { Position = value });
        _otherBackColor.Click += (_, _) => AskColor(_settings.BackColor, color => _settings with { BackColor = color });
        _otherTextColor.Click += (_, _) => AskColor(_settings.TextColor, color => _settings with { TextColor = color });
        _darkening.ValueChanged += (_, _) =>
            ApplyInput(settings => settings with { Darkening = _darkening.Value * LockScreenSettings.DarkeningStep });
        _message.TextChanged += (_, _) => ApplyInput(settings => settings with { Message = ScreenMessage.Clean(_message.Text) });
        _showTime.CheckedChanged += (_, _) => ApplyInput(settings => settings with { ShowsTime = _showTime.Checked });
        _showDate.CheckedChanged += (_, _) => ApplyInput(settings => settings with { ShowsDate = _showDate.Checked });
        _choosePicture.Click += async (_, _) => await ChoosePictureAsync();
        _reset.Click += (_, _) => Apply(LockScreenSettings.Black);
        _cancel.Click += (_, _) => Close();
        _save.Click += async (_, _) => await SaveAsync();
    }

    /// <summary>Not for the changes made by <see cref="Apply"/> itself.</summary>
    private void ApplyInput(Func<LockScreenSettings, LockScreenSettings> change)
    {
        if (!_isShowing)
        {
            Apply(change(_settings));
        }
    }

    private void Apply(LockScreenSettings settings)
    {
        _settings = settings;
        _isShowing = true;
        SuspendLayout();
        try
        {
            _models.ForEach(model => model.Button.Checked = model.Settings == settings);
            _otherMonitors.Show(settings.OtherMonitors);
            _background.Show(settings.Background);
            _backColors.Show(settings.BackColor);
            _textColors.Show(settings.TextColor);
            _clockSizes.Show(settings.ClockSize);
            _positions.Show(settings.Position);
            ShowColor(_otherBackColor, settings.BackColor);
            ShowColor(_otherTextColor, settings.TextColor);
            _darkening.Value = settings.Darkening / LockScreenSettings.DarkeningStep;
            _darkeningLabel.Text = _darkening.AccessibleName = AppearanceText.Darkening(settings.Darkening);
            _showTime.Checked = settings.ShowsTime;
            _showDate.Checked = settings.ShowsDate;
            if (ScreenMessage.Clean(_message.Text) != settings.Message)
            {
                _message.Text = settings.Message.ReplaceLineEndings("\r\n");
            }

            // Hiding the focused control would send the focus elsewhere: only the background choice does it.
            _colorChoices.Visible = settings.Background == LockScreenBackground.Color;
            _pictureChoices.Visible = settings.Background == LockScreenBackground.Picture;
            _clockSizes.Visible = settings.ShowsTime;
        }
        finally
        {
            ResumeLayout(performLayout: true);
            _isShowing = false;
        }

        // Some choices hide others.
        FitToScreen();

        ShowPreviews();
        ShowSaveState(AppearanceText.Save);
    }

    private void ShowPreviews()
    {
        var usesPicture = _settings.Background == LockScreenBackground.Picture;
        var backdrop = CreateBackdrop(_frames?.Preview);
        var isReadable = backdrop.IsReadable;
        _preview.Show(backdrop, _monitor);
        _otherPreview.Show(
            _settings.OtherMonitors == OtherMonitors.SameBackground ? CreateBackdrop(_frames?.OtherPreview) : null, _monitor);

        if (usesPicture && _picture.IsEmpty)
        {
            ShowNote(AppearanceText.PictureNeeded, isWarning: true);
        }
        else if (!usesPicture || _frames is not null)
        {
            ShowNote(
                isReadable ? AppearanceText.Readable : usesPicture ? AppearanceText.UnreadablePicture : AppearanceText.UnreadableColor,
                isWarning: !isReadable);
        }

        Backdrop CreateBackdrop(PixelImage? display) => usesPicture && display is not null && _frames is { } frames
            ? Backdrop.WithPicture(_settings, display, frames.Sample, _monitor.Bounds.Size, _monitor.Dpi, hasCountdown: false)
            : Backdrop.Plain(_settings);
    }

    private void ShowNote(string text, bool isWarning)
    {
        _note.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText
            : isWarning ? Color.FromArgb(0xA4, 0x26, 0x2C)
            : Color.FromArgb(0x4A, 0x4A, 0x4A);
        if (_note.Text != text)
        {
            _note.Text = text;
            _note.AccessibilityObject.RaiseLiveRegionChanged();
        }
    }

    private void ShowSaveState(string text)
    {
        _save.Text = _save.AccessibleName = text;
        _save.Enabled = !_isBusy && (_settings.Background == LockScreenBackground.Color || !_picture.IsEmpty);
    }

    private void ShowColor(Button button, Rgb color)
    {
        button.AccessibleDescription = color.ToString();
        var side = LogicalToDeviceUnits(16);
        var image = new Bitmap(side, side);
        using (var graphics = Graphics.FromImage(image))
        {
            graphics.Clear(ToColor(color));
            graphics.DrawRectangle(SystemPens.ControlDark, 0, 0, side - 1, side - 1);
        }

        var previous = button.Image;
        button.Image = image;
        previous?.Dispose();
    }

    private void AskColor(Rgb current, Func<Rgb, LockScreenSettings> change)
    {
        using var dialog = new ColorDialog { Color = ToColor(current), FullOpen = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            Apply(change(new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B)));
        }
    }

    /// <summary>A model keeps the picture already chosen; one that needs a picture asks for it first.</summary>
    private async void OnModel(LockScreenSettings settings)
    {
        if (settings.Background == LockScreenBackground.Color || !_picture.IsEmpty || await ChoosePictureAsync())
        {
            Apply(settings);
        }
    }

    private async Task<bool> ChoosePictureAsync()
    {
        if (_isBusy)
        {
            return false;
        }

        // Only this window waits for the answer, not its thread.
        Enabled = false;
        string? path;
        try
        {
            path = await _pictureQuestion.AskAsync();
        }
        finally
        {
            Enabled = true;
        }

        if (IsDisposed)
        {
            return false;
        }

        Activate();
        if (path is null)
        {
            return false;
        }

        SetBusy(true);
        _pictureState.Text = AppearanceText.PictureReading;
        var (picture, problem) = await Task.Run(() => PictureFile.Import(path));
        if (IsDisposed)
        {
            return false;
        }

        SetBusy(false);
        if (picture is null)
        {
            ShowPictureState();
            Dialogs.ShowPictureProblem(this, AppearanceText.Describe(problem));
            return false;
        }

        _picture = picture;
        _frames = null;
        await LoadFramesAsync();
        return !IsDisposed;
    }

    private void SetBusy(bool isBusy)
    {
        _isBusy = isBusy;
        _choosePicture.Enabled = !isBusy;
        ShowSaveState(AppearanceText.Save);
    }

    private void ShowPictureState() =>
        _pictureState.Text = _picture.IsEmpty ? AppearanceText.NoPicture : AppearanceText.PictureChosen;

    /// <summary>Reduces the picture for the current sizes, then shows it.</summary>
    private async Task LoadFramesAsync()
    {
        ShowPictureState();
        if (_picture.IsEmpty)
        {
            return;
        }

        var request = ++_framesRequest;
        var (picture, monitor) = (_picture, _monitor.Bounds.Size);
        var (size, otherSize) = (_preview.ClientSize, _otherPreview.ClientSize);
        Frames? frames = null;
        try
        {
            frames = await Task.Run(() =>
            {
                _ = PictureHeader.TryRead(picture.Span, out var header);
                var source = PixelImage.Decode(picture.ToArray(), header, SavedLockScreen.MaxPictureSide);
                return new Frames(source.Cover(size), source.Cover(otherSize), Backdrop.CreateSample(source, monitor));
            });
        }
        catch (Exception exception) when (exception is ArgumentException or ExternalException or OutOfMemoryException)
        {
            // Saved, then damaged by something else: as if there was none.
        }

        if (!IsDisposed && request == _framesRequest)
        {
            _frames = frames;
            _picture = frames is null ? default : _picture;
            ShowPictureState();
            ShowPreviews();
            ShowSaveState(_save.Text);
        }
    }

    private async Task SaveAsync()
    {
        SetBusy(true);
        var saved = new SavedLockScreen(_settings, _picture);
        var isSaved = await _saveAsync(saved);
        if (IsDisposed)
        {
            return;
        }

        SetBusy(false);
        if (isSaved)
        {
            // Unless something was changed while it was being written.
            ShowSaveState(saved == new SavedLockScreen(_settings, _picture) ? AppearanceText.Saved : AppearanceText.Save);
        }
        else
        {
            Dialogs.ShowLockScreenNotSaved(this);
        }
    }

    private void FitPreviews()
    {
        if (!_monitor.Bounds.IsEmpty)
        {
            _preview.Size = Fit(_monitor.Bounds.Size, LogicalToDeviceUnits(LargestPreview));
            _otherPreview.Size = Fit(_monitor.Bounds.Size, LogicalToDeviceUnits(LargestSmallPreview));
        }
    }

    /// <summary>As large as the content if there is room, with scroll bars otherwise.</summary>
    private void FitToScreen()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        // The size of the content follows the previews only after a layout.
        _content.PerformLayout();
        var needed = _content.GetPreferredSize(Size.Empty);
        var room = Screen.FromControl(this).WorkingArea.Size - (Size - ClientSize);
        var height = needed.Height + _footer.Height;

        // Only when needed: otherwise, two scroll bars can stay there because of each other.
        _scroller.AutoScroll = height > room.Height || needed.Width > room.Width;
        var width = needed.Width + (_scroller.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0);
        ClientSize = new Size(Math.Min(width, room.Width), Math.Min(height, room.Height));
    }
}
