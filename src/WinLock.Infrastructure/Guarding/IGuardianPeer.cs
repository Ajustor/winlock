namespace WinLock.Infrastructure.Guarding;

/// <summary>Starts guardians. The only implementation starts a real process.</summary>
internal interface IGuardianLauncher
{
    /// <summary>Returns before the guardian is connected, or throws if it cannot start.</summary>
    /// <param name="changed">Called from any thread whenever something changes; must not block.</param>
    IGuardianPeer Launch(Action changed);
}

/// <summary>A guardian process, seen from the application. No method blocks.</summary>
internal interface IGuardianPeer : IDisposable
{
    /// <summary>The guardian, and nobody else, is at the other end of the channel.</summary>
    bool IsConnected { get; }

    /// <summary>The channel is broken: the guardian can no longer be heard.</summary>
    bool IsClosed { get; }

    bool HasExited { get; }

    bool TryReceive(out GuardMessage message);

    void Send(GuardMessage message);

    /// <summary>Closes the channel. A guardian that is not armed then ends by itself.</summary>
    void Leave();

    void Terminate();
}
