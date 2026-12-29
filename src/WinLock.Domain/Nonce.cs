using System.Security.Cryptography;

namespace WinLock.Domain;

public enum NonceConsumption
{
    AlreadyUsed,
    Expired,
    Accepted,
}

/// <summary>
/// Challenge of one connection. The connection owns the instance, so an answer can only be checked
/// against the nonce that was sent on that same connection.
/// </summary>
public sealed class Nonce
{
    public const int Length = 32;

    public static readonly TimeSpan Validity = TimeSpan.FromSeconds(30);

    private readonly byte[] _bytes;
    private readonly TimeProvider _time;
    private readonly long _issuedAt;
    private int _consumed;

    public Nonce(ReadOnlySpan<byte> bytes, TimeProvider time)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(bytes.Length, Length);
        ArgumentNullException.ThrowIfNull(time);
        _bytes = bytes.ToArray();
        _time = time;
        _issuedAt = time.GetTimestamp();
    }

    public ReadOnlySpan<byte> Bytes => _bytes;

    public static Nonce Create(TimeProvider time) => new(RandomNumberGenerator.GetBytes(Length), time);

    /// <summary>Consumes the nonce. Only the first call can be accepted, whatever its result.</summary>
    public NonceConsumption Consume()
    {
        if (Interlocked.Exchange(ref _consumed, 1) != 0)
        {
            return NonceConsumption.AlreadyUsed;
        }

        return _time.GetElapsedTime(_issuedAt) < Validity ? NonceConsumption.Accepted : NonceConsumption.Expired;
    }
}
