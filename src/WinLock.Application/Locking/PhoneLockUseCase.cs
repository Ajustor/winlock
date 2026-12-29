using WinLock.Application.Ports;
using WinLock.Application.Protocol;
using WinLock.Domain;

namespace WinLock.Application.Locking;

/// <summary>
/// Decides whether a lock request is genuine. It does not lock anything itself. The failures are not
/// counted: locking opens nothing, and must remain possible while unlocking is refused.
/// </summary>
/// <param name="store">Paired phone.</param>
/// <param name="verifier">Signature check.</param>
public sealed class PhoneLockUseCase(IPairingStore store, ISignatureVerifier verifier)
{
    /// <param name="request">Message received from the phone.</param>
    /// <param name="nonce">Nonce sent on the connection that received the request.</param>
    public PhoneLockOutcome Execute(LockMessage request, Nonce nonce)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nonce);

        // First, so that every attempt burns the nonce whatever happens next.
        var consumption = nonce.Consume();
        if (consumption != NonceConsumption.Accepted)
        {
            return consumption == NonceConsumption.Expired ? PhoneLockOutcome.NonceExpired : PhoneLockOutcome.NonceUsed;
        }

        PairingState state;
        try
        {
            state = store.Load();
        }
        catch (PairingStoreException)
        {
            return PhoneLockOutcome.StoreUnavailable;
        }

        if (state.Phone is not { } phone)
        {
            return PhoneLockOutcome.NotPaired;
        }

        // Without a lock key, its identifier is empty, and so could be the one of the request.
        if (!phone.CanLock || !phone.LockKeyId.SequenceEqual(request.KeyId))
        {
            return PhoneLockOutcome.UnknownKey;
        }

        return verifier.Verify(phone.LockPublicKey, SignedPayload.ForLock(state.PcId, nonce), request.Signature)
            ? PhoneLockOutcome.Accepted
            : PhoneLockOutcome.InvalidSignature;
    }
}
