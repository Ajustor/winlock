using WinLock.Application.Ports;

namespace WinLock.Application.Tests.Fakes;

/// <summary>Accepts one exact combination of key, payload and signature.</summary>
internal sealed class FakeSignatureVerifier(byte[] publicKey, byte[] payload, byte[] signature) : ISignatureVerifier
{
    private int _calls;

    public int Calls => _calls;

    /// <summary>Runs during the check, to interleave another attempt.</summary>
    public Action? DuringVerify { get; set; }

    /// <summary>Length of a P-256 key: the real check is tested with the infrastructure.</summary>
    public bool IsUsable(ReadOnlySpan<byte> publicKey) => publicKey.Length == 91;

    public bool Verify(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data, ReadOnlySpan<byte> candidate)
    {
        Interlocked.Increment(ref _calls);
        DuringVerify?.Invoke();
        return key.SequenceEqual(publicKey) && data.SequenceEqual(payload) && candidate.SequenceEqual(signature);
    }
}
