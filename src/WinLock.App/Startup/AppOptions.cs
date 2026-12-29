using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace WinLock.App.Startup;

/// <param name="ReleaseAfterSeconds">Set in every debug build, never in a release build.</param>
internal sealed record AppOptions(int? ReleaseAfterSeconds)
{
    public const int MaxReleaseSeconds = 120;

    private const string ReleaseOption = "--dev-release-after";

    /// <summary>Whether this executable is a debug build.</summary>
    public static bool IsDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>Accepts nothing but the exact expected arguments. Has no effect.</summary>
    /// <param name="args">Command line.</param>
    /// <param name="isDebugBuild">Whether the automatic release is mandatory or forbidden.</param>
    /// <param name="options">Set on success.</param>
    /// <param name="error">Set on failure, in French, to be displayed.</param>
    public static bool TryParse(
        IReadOnlyList<string> args,
        bool isDebugBuild,
        [NotNullWhen(true)] out AppOptions? options,
        [NotNullWhen(false)] out string? error)
    {
        options = null;
        error = null;
        if (!isDebugBuild)
        {
            if (args.Count == 0)
            {
                options = new AppOptions(ReleaseAfterSeconds: null);
                return true;
            }

            error = args.Contains(ReleaseOption)
                ? $"{ReleaseOption} est réservé au développement : cette option ouvrirait le verrou."
                : $"Option inconnue : {args[0]}";
            return false;
        }

        if (args.Count == 0)
        {
            error = $"Version de développement : {ReleaseOption} <1-{MaxReleaseSeconds}> est obligatoire.";
        }
        else if (args[0] != ReleaseOption)
        {
            error = $"Option inconnue : {args[0]}";
        }
        else if (args.Count > 2)
        {
            error = $"Argument en trop : {args[2]}";
        }
        else if (args.Count < 2
            || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 1 or > MaxReleaseSeconds)
        {
            error = $"{ReleaseOption} attend un entier de 1 à {MaxReleaseSeconds}.";
        }
        else
        {
            options = new AppOptions(seconds);
        }

        return options is not null;
    }
}
