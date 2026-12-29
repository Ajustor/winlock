using WinLock.Application.Ports;
using WinLock.Application.Protocol;
using WinLock.Domain;

namespace WinLock.Application.Unlocking;

/// <summary>Decides whether an unlock request is genuine. It does not unlock anything itself.</summary>
/// <param name="store">Paired phone.</param>
/// <param name="verifier">Signature check.</param>
/// <param name="limiter">Shared with pairing and by all connections.</param>
public sealed class UnlockUseCase(IPairingStore store, ISignatureVerifier verifier, FailureLimiter limiter)
{
    /// <param name="request">Message received from the phone.</param>
    /// <param name="nonce">Nonce sent on the connection that received the request.</param>
    public UnlockOutcome Execute(UnlockMessage request, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nonce);

        // First, so that every attempt burns the nonce whatever happens next.
        var consumption = nonce.Consume();
        if (consumption != NonceConsumption.Accepted)
        {
            return consumption == NonceConsumption.Expired ? UnlockOutcome.NonceExpired : UnlockOutcome.NonceUsed;
        }

        if (limiter.IsBlocked)
        {
            return UnlockOutcome.TooManyFailures;
        }

        PairingState state;
        try
        {
            state = store.Load();
        }
        catch (PairingStoreException)
        {
            return UnlockOutcome.StoreUnavailable;
        }

        if (state.Phone is not { } phone)
        {
            return UnlockOutcome.NotPaired;
        }

        if (!phone.KeyId.SequenceEqual(request.KeyId))
        {
            return UnlockOutcome.UnknownKey;
        }

        if (!verifier.Verify(phone.PublicKey, SignedPayload.ForUnlock(state.PcId, nonce), request.Signature))
        {
            limiter.RecordFailure();
            return UnlockOutcome.InvalidSignature;
        }

        return limiter.TryRecordSuccess() ? UnlockOutcome.Accepted : UnlockOutcome.TooManyFailures;
    }
}
