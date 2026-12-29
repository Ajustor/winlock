using System.Globalization;

namespace WinLock.Spike;

/// <summary>Options validées. Toute combinaison inconnue ou incomplète est refusée avant le moindre effet.</summary>
internal sealed record SpikeOptions(bool Probe, int ReleaseAfterSeconds, bool LockOnSwitch, bool SelfTest)
{
    public const int MaxReleaseSeconds = 120;

    public const string Usage = """
        Usage :
          WinLock.Spike --probe
              Lecture seule : moniteurs, élévation, tactile, alimentation, politiques.
          WinLock.Spike --dev-release-after <1-120> [--lock-on-switch] [--self-test]
              Verrouille l'écran, puis libère tout après le délai indiqué.
              --lock-on-switch  appelle LockWorkStation à la bascule vers le bureau sécurisé
              --self-test       clic, saisie et capture simulés sous l'écran noir
        """;

    public static SpikeOptions? Parse(IReadOnlyList<string> args, out string error)
    {
        bool probe = false, lockOnSwitch = false, selfTest = false;
        int? releaseAfter = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!seen.Add(arg))
            {
                error = $"Option répétée : {arg}";
                return null;
            }

            switch (arg)
            {
                case "--probe":
                    probe = true;
                    break;
                case "--lock-on-switch":
                    lockOnSwitch = true;
                    break;
                case "--self-test":
                    selfTest = true;
                    break;
                case "--dev-release-after":
                    if (i + 1 >= args.Count
                        || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                        || seconds is < 1 or > MaxReleaseSeconds)
                    {
                        error = $"--dev-release-after attend un entier de 1 à {MaxReleaseSeconds}.";
                        return null;
                    }

                    releaseAfter = seconds;
                    i++;
                    break;
                default:
                    error = $"Option inconnue : {arg}";
                    return null;
            }
        }

        if (probe)
        {
            error = args.Count == 1 ? "" : "--probe s'utilise seul.";
            return args.Count == 1 ? new SpikeOptions(true, 0, false, false) : null;
        }

        if (releaseAfter is not { } delay)
        {
            error = "--dev-release-after est obligatoire pour verrouiller.";
            return null;
        }

        error = "";
        return new SpikeOptions(false, delay, lockOnSwitch, selfTest);
    }
}
