using WinLock.Application.Ports;
using WinLock.Application.Protocol;
using WinLock.Domain;

namespace WinLock.Application.Pairing;

/// <summary>Shows the code to the PC user and returns their answer.</summary>
/// <param name="code">6 digits, also displayed by the phone.</param>
/// <param name="phoneName">Chosen by the phone: display it, do not trust it.</param>
/// <param name="cancellationToken">Cancelled when the answer no longer matters: dismiss the question.</param>
public delegate Task<bool> ConfirmPairing(string code, string phoneName, CancellationToken cancellationToken);

/// <summary>Replaces the paired phone, if a pairing window is open and the PC user agrees.</summary>
/// <param name="store">Where the phone is saved.</param>
/// <param name="verifier">Signature check.</param>
/// <param name="limiter">Shared with unlocking and by all connections.</param>
/// <param name="window">Opened by the PC user.</param>
public sealed class PairPhoneUseCase(
    IPairingStore store,
    ISignatureVerifier verifier,
    FailureLimiter limiter,
    PairingWindow window)
{
    /// <param name="request">Message received from the phone.</param>
    /// <param name="nonce">Nonce sent on the connection that received the request.</param>
    /// <param name="confirm">Asks the PC user.</param>
    /// <param name="cancellationToken">Cancelled when the connection drops: nothing is stored.</param>
    public async Task<PairingOutcome> ExecuteAsync(
        PairMessage request,
        Nonce nonce,
        ConfirmPairing confirm,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nonce);
        ArgumentNullException.ThrowIfNull(confirm);

        // First, so that every attempt burns the nonce whatever happens next.
        var consumption = nonce.Consume();
        if (consumption != NonceConsumption.Accepted)
        {
            return consumption == NonceConsumption.Expired ? PairingOutcome.NonceExpired : PairingOutcome.NonceUsed;
        }

        if (!window.TryBegin(out var pairing))
        {
            return PairingOutcome.WindowClosed;
        }

        using (pairing)
        {
            if (limiter.IsBlocked)
            {
                return PairingOutcome.TooManyFailures;
            }

            if (!PairedPhone.TryCreate(request.PublicKey, request.PhoneName, out var phone))
            {
                return PairingOutcome.InvalidPhone;
            }

            PcId pcId;
            try
            {
                pcId = store.Load().PcId;
            }
            catch (PairingStoreException)
            {
                return PairingOutcome.StoreUnavailable;
            }

            // Proves that the phone holds the key. It does not clear the failures: anyone can sign
            // with a key of their own.
            if (!verifier.Verify(phone.PublicKey, SignedPayload.ForPairing(pcId, nonce), request.Signature))
            {
                limiter.RecordFailure();
                return PairingOutcome.InvalidSignature;
            }

            var code = PairingCode.Derive(phone.PublicKey, pcId, nonce);
            var confirmed = await AskAsync(confirm, code, phone.Name, pairing.WindowClosed, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            // Single commit point: fails if the window was closed or expired while the user was deciding.
            if (!pairing.TryClose())
            {
                return PairingOutcome.WindowClosed;
            }

            if (!confirmed)
            {
                return PairingOutcome.Rejected;
            }

            try
            {
                store.SavePhone(phone);
            }
            catch (PairingStoreException)
            {
                return PairingOutcome.StoreUnavailable;
            }

            limiter.TryRecordSuccess();
            return PairingOutcome.Paired;
        }
    }

    private static async Task<bool> AskAsync(
        ConfirmPairing confirm,
        string code,
        string phoneName,
        CancellationToken windowClosed,
        CancellationToken cancellationToken)
    {
        using var abandoned = CancellationTokenSource.CreateLinkedTokenSource(windowClosed, cancellationToken);
        try
        {
            // WaitAsync: a dialog that ignores the cancellation must not hold the request open.
            return await confirm(code, phoneName, abandoned.Token).WaitAsync(abandoned.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
