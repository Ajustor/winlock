using WinLock.Application.Appearance;
using WinLock.Domain;

namespace WinLock.Application.Ports;

/// <summary>Choices of the user for the lock screen. Reads and writes files: never on the way to a lock.</summary>
public interface ILockScreenStore
{
    /// <summary>
    /// Never throws. Without a valid choice, returns the black screen; without a valid picture, returns the
    /// other choices alone. Both are logged, except the absence of any choice.
    /// </summary>
    SavedLockScreen Load();

    /// <summary>All or nothing. Returns false, and logs why, if nothing was saved.</summary>
    bool TrySave(SavedLockScreen lockScreen);
}

/// <param name="Settings">Always valid.</param>
/// <param name="Picture">
/// JPEG file made by WinLock, or empty. May be there without being used, and be missing although
/// <paramref name="Settings"/> asks for it: the background is then black.
/// </param>
public sealed record SavedLockScreen(LockScreenSettings Settings, ReadOnlyMemory<byte> Picture)
{
    public const int MaxPictureBytes = 12 * 1024 * 1024;

    /// <summary>Largest width or height of <see cref="Picture"/>: that of a 4K monitor.</summary>
    public const int MaxPictureSide = 3840;

    public static SavedLockScreen Default { get; } = new(LockScreenSettings.Black, default);

    /// <summary>
    /// Whether these bytes start and end like a picture made by WinLock. It may still be damaged in between.
    /// </summary>
    public static bool IsPicture(ReadOnlySpan<byte> bytes) =>
        bytes.Length <= MaxPictureBytes
        && bytes.EndsWith((ReadOnlySpan<byte>)[0xFF, 0xD9])
        && PictureHeader.TryRead(bytes, out var header)
        && header is { Format: PictureFormat.Jpeg, Width: <= MaxPictureSide, Height: <= MaxPictureSide };
}
