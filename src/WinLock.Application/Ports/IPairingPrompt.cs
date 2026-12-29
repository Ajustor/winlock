using WinLock.Application.Pairing;

namespace WinLock.Application.Ports;

/// <summary>Where the PC user compares the codes.</summary>
public interface IPairingPrompt
{
    /// <summary>Shows the question. Called from any thread; does not block.</summary>
    /// <param name="code">6 digits, also displayed by the phone.</param>
    /// <param name="phoneName">Chosen by the phone: display it, do not trust it.</param>
    IPairingQuestion Ask(string code, string phoneName);
}

public interface IPairingQuestion
{
    /// <summary>Completes when the user answers; possibly never.</summary>
    Task<bool> Answer { get; }

    /// <summary>
    /// Called once, from any thread: the question no longer matters, whether it was answered or not.
    /// Another question may already have replaced it.
    /// </summary>
    /// <param name="outcome">Null if the connection ended first: the phone can try again.</param>
    void Finish(PairingOutcome? outcome);
}
