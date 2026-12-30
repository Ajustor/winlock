namespace WinLock.Domain;

public enum LockScreenBackground
{
    Color,
    Picture,
}

public enum OtherMonitors
{
    Black,

    /// <summary>Same background, without any text.</summary>
    SameBackground,
}

public enum ClockSize
{
    Small,
    Medium,
    Large,
}

/// <summary>Row by row, from the top left.</summary>
public enum TextPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    MiddleCenter,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>
/// Appearance of the lock screen. The emergency line is not part of it: it is always displayed. The
/// default values are the black screen.
/// </summary>
public sealed record LockScreenSettings
{
    public const int MaxDarkening = 80;

    public const int DarkeningStep = 5;

    /// <summary>Models offered to the user. « Noir » is also what applies without any valid choice.</summary>
    public static LockScreenSettings Black { get; } = new();

    public static LockScreenSettings Photo { get; } = new()
    {
        Background = LockScreenBackground.Picture,
        TextColor = Rgb.White,
        ShowsDate = true,
        ClockSize = ClockSize.Large,
        Position = TextPosition.BottomLeft,
        OtherMonitors = OtherMonitors.SameBackground,
    };

    public static LockScreenSettings Note { get; } = new()
    {
        BackColor = new Rgb(0x12, 0x34, 0x3B),
        TextColor = new Rgb(0xF2, 0xE3, 0xC6),
        Message = "Je reviens vite. Des tâches tournent sur ce PC, merci de ne pas l'éteindre.",
        ShowsDate = true,
        ClockSize = ClockSize.Large,
        Position = TextPosition.MiddleLeft,
        OtherMonitors = OtherMonitors.SameBackground,
    };

    public static LockScreenSettings Discreet { get; } = new()
    {
        TextColor = new Rgb(0x7D, 0x7D, 0x7D),
        Message = "",
        ShowsTime = false,
        Position = TextPosition.BottomRight,
    };

    public LockScreenBackground Background { get; init; }

    /// <summary>Not used by a picture, but kept for the next change of mind.</summary>
    public Rgb BackColor { get; init; }

    /// <summary>Part of black put over the picture, in percent.</summary>
    public int Darkening { get; init; } = 45;

    public Rgb TextColor { get; init; } = new(0x8A, 0x8A, 0x8A);

    /// <summary>As returned by <see cref="ScreenMessage.Clean"/>. Empty: only says that the PC is locked.</summary>
    public string Message { get; init; } = "Verrouillé. Déverrouillez avec votre téléphone.";

    public bool ShowsTime { get; init; } = true;

    public bool ShowsDate { get; init; }

    public ClockSize ClockSize { get; init; } = ClockSize.Medium;

    public TextPosition Position { get; init; } = TextPosition.MiddleCenter;

    public OtherMonitors OtherMonitors { get; init; }

    /// <summary>To check whatever comes from a file, which any program of the user can write.</summary>
    public bool IsValid =>
        Enum.IsDefined(Background)
        && Enum.IsDefined(ClockSize)
        && Enum.IsDefined(Position)
        && Enum.IsDefined(OtherMonitors)
        && Darkening is >= 0 and <= MaxDarkening
        && Darkening % DarkeningStep == 0
        && Message is not null
        && ScreenMessage.Clean(Message) == Message;
}
