using System.Globalization;
using WinLock.Domain;

namespace WinLock.App.Appearance;

/// <summary>Texts of the window of the lock screen.</summary>
internal static class AppearanceText
{
    public const string Title = "WinLock : écran de verrouillage";
    public const string Preview = "Aperçu";
    public const string OtherMonitors = "Autres écrans";
    public const string Models = "Modèles";
    public const string Background = "Fond";
    public const string BackgroundKind = "Type de fond";
    public const string BackColor = "Couleur du fond";
    public const string OtherBackColor = "Autre couleur de fond";
    public const string Picture = "Votre image (JPEG ou PNG)";
    public const string PictureFilter = "Images JPEG ou PNG|*.jpg;*.jpeg;*.png";
    public const string ChoosePicture = "Choisir une image…";
    public const string NoPicture = "Aucune image choisie.";
    public const string PictureReading = "Lecture de l'image…";
    public const string PictureChosen = "Image choisie.";
    public const string TextColor = "Couleur du texte";
    public const string OtherTextColor = "Autre couleur de texte";
    public const string OtherColor = "Autre…";
    public const string Message = "Message";
    public const string Clock = "Horloge";
    public const string ShowTime = "Afficher l'heure";
    public const string ShowDate = "Afficher la date";
    public const string ClockSize = "Taille de l'heure";
    public const string Position = "Position du texte";
    public const string Reset = "Rétablir l'écran noir";
    public const string Cancel = "Annuler";
    public const string Save = "Enregistrer";
    public const string Saved = "Enregistré";

    public const string Readable = "Le texte se lit bien sur ce fond.";
    public const string UnreadablePicture = "Texte peu lisible : assombrissez l'image ou changez la couleur du texte.";
    public const string UnreadableColor = "Texte peu lisible : choisissez une couleur plus contrastée.";
    public const string PictureNeeded = "Choisissez une image, ou revenez à une couleur unie.";

    public static readonly string MessageHelp =
        $"{ScreenMessage.MaxLength} caractères au plus. La ligne de secours reste toujours affichée.";

    public static readonly (string Name, LockScreenSettings Settings)[] AllModels =
    [
        ("Noir", LockScreenSettings.Black),
        ("Photo", LockScreenSettings.Photo),
        ("Message", LockScreenSettings.Note),
        ("Discret", LockScreenSettings.Discreet),
    ];

    public static readonly (string Name, LockScreenBackground Value)[] Backgrounds =
        [("Couleur unie", LockScreenBackground.Color), ("Image", LockScreenBackground.Picture)];

    public static readonly (string Name, OtherMonitors Value)[] OtherMonitorsChoices =
        [("Noirs", Domain.OtherMonitors.Black), ("Même fond, sans texte", Domain.OtherMonitors.SameBackground)];

    public static readonly (string Name, ClockSize Value)[] ClockSizes =
        [("Petite", Domain.ClockSize.Small), ("Moyenne", Domain.ClockSize.Medium), ("Grande", Domain.ClockSize.Large)];

    public static readonly (string Name, Rgb Value)[] BackColors =
    [
        ("Noir", Rgb.Black),
        ("Bleu pétrole", new Rgb(0x12, 0x34, 0x3B)),
        ("Prune", new Rgb(0x2B, 0x1D, 0x3A)),
        ("Brun", new Rgb(0x3A, 0x1F, 0x1A)),
        ("Vert sombre", new Rgb(0x1F, 0x33, 0x24)),
    ];

    public static readonly (string Name, Rgb Value)[] TextColors =
    [
        ("Gris", new Rgb(0x8A, 0x8A, 0x8A)),
        ("Blanc", Rgb.White),
        ("Sable", new Rgb(0xF2, 0xE3, 0xC6)),
        ("Bleu clair", new Rgb(0x9F, 0xD3, 0xE6)),
        ("Corail", new Rgb(0xF0, 0xA5, 0x8F)),
    ];

    public static readonly (string Name, TextPosition Value)[] Positions =
    [
        ("En haut à gauche", TextPosition.TopLeft),
        ("En haut au centre", TextPosition.TopCenter),
        ("En haut à droite", TextPosition.TopRight),
        ("Au milieu à gauche", TextPosition.MiddleLeft),
        ("Au centre", TextPosition.MiddleCenter),
        ("Au milieu à droite", TextPosition.MiddleRight),
        ("En bas à gauche", TextPosition.BottomLeft),
        ("En bas au centre", TextPosition.BottomCenter),
        ("En bas à droite", TextPosition.BottomRight),
    ];

    public static string Darkening(int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"Assombrir l'image : {percent} %");

    /// <summary>What is wrong with the chosen file, then what to do.</summary>
    public static string Describe(PictureProblem problem) => problem switch
    {
        PictureProblem.CannotRead =>
            "Cette image n'a pas pu être ouverte. Vérifiez qu'elle existe encore et qu'aucun autre programme ne l'utilise.",
        PictureProblem.NotJpegOrPng => "Ce fichier n'est pas une image JPEG ou PNG. Choisissez-en un autre.",
        PictureProblem.TooLarge =>
            $"Cette image est trop grande. La limite est de {PictureFile.MaxPixels / 1_000_000} millions de pixels "
            + $"et de {PictureFile.MaxFileBytes / (1024 * 1024)} Mo.",
        _ => "Cette image est abîmée. Choisissez-en une autre.",
    };
}
