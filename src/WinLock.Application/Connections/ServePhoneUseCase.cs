using System.Diagnostics.CodeAnalysis;
using WinLock.Application.Locking;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;
using WinLock.Application.Protocol;
using WinLock.Application.Unlocking;
using WinLock.Domain;

namespace WinLock.Application.Connections;

/// <summary>
/// Handles the connections of phones: <c>hello</c>, one request, its <c>result</c>, then the end. One
/// instance serves every connection. Logs never contain what the phone sent.
/// </summary>
/// <param name="store">Identity of this PC.</param>
/// <param name="unlock">Decides on unlock requests.</param>
/// <param name="pair">Decides on pairing requests.</param>
/// <param name="controller">State of the lock, and the only way to unlock.</param>
/// <param name="prompt">Asks the PC user to compare the codes.</param>
/// <param name="pcName">Displayed by the phone.</param>
/// <param name="time">Clock.</param>
/// <param name="log">Diagnostic log.</param>
public sealed class ServePhoneUseCase(
    IPairingStore store,
    UnlockUseCase unlock,
    PairPhoneUseCase pair,
    LockController controller,
    IPairingPrompt prompt,
    string pcName,
    TimeProvider time,
    IEventLog log)
{
    public const int MaxConnections = 4;

    /// <summary>Longest time to send one message.</summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Longest wait for the phone to leave after the <c>result</c>.</summary>
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    private readonly ConnectionSlots _slots = new(MaxConnections);

    /// <summary>
    /// Serves one connection until its end, then closes it. Never throws: a phone must not be able to
    /// end the process that protects the session.
    /// </summary>
    public async Task ServeAsync(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var connection = new PhoneConnection(stream, time);
        try
        {
            if (!_slots.TryEnter(connection))
            {
                log.Write("Phone connection refused: too many at once.");
                return;
            }

            await ConverseAsync(connection).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            log.Write($"Phone connection failed: {Describe(exception)}");
        }
        finally
        {
            _slots.Leave(connection);
            Close(connection);
        }
    }

    private async Task ConverseAsync(PhoneConnection connection)
    {
        if (!TryLoadPcId(out var pcId))
        {
            // The protocol has no other first message than hello.
            return;
        }

        // Started together: past the validity of the nonce, no request can be accepted any more.
        var nonce = Nonce.Create(time);
        using var expiry = new CancellationTokenSource(Nonce.Validity, time);

        var hello = HelloMessage.Create(pcId, pcName, ToProtocol(controller.State), nonce);
        if (!await connection.TrySendAsync(hello, SendTimeout).ConfigureAwait(false))
        {
            return;
        }

        var frame = await connection.ReadFrameAsync(expiry.Token).ConfigureAwait(false);
        if (frame is not { } received || received.Status == FrameStatus.EndOfStream)
        {
            // Usual end: the phone only wanted to know the state.
            return;
        }

        if (received.Status != FrameStatus.Complete)
        {
            // Closed without reading any further.
            await RefuseMalformedAsync(connection).ConfigureAwait(false);
            return;
        }

        connection.WatchEnd();
        if (!MessageCodec.TryDecode(received.Body.Span, out var request))
        {
            await RefuseMalformedAsync(connection).ConfigureAwait(false);
        }
        else if (await HandleAsync(request, nonce, connection).ConfigureAwait(false) is { } result
            && !await connection.TrySendAsync(result, SendTimeout).ConfigureAwait(false))
        {
            log.Write("The phone left before the answer.");
        }

        await connection.WaitForEndAsync(CloseTimeout).ConfigureAwait(false);
    }

    /// <summary>Returns null if there is nobody left to answer to.</summary>
    private async Task<ResultMessage?> HandleAsync(PhoneMessage request, Nonce nonce, PhoneConnection connection)
    {
        try
        {
            return request switch
            {
                UnlockMessage message => await UnlockAsync(message, nonce, connection).ConfigureAwait(false),
                PairMessage message => await PairAsync(message, nonce, connection).ConfigureAwait(false),
                _ => new ResultMessage(ResultReason.MalformedMessage),
            };
        }
        catch (OperationCanceledException) when (connection.Ended.IsCancellationRequested)
        {
            log.Write("Pairing interrupted: the connection ended.");
            return null;
        }
        catch (Exception exception)
        {
            log.Write($"Phone request failed: {Describe(exception)}");
            return new ResultMessage(ResultReason.InternalError);
        }
    }

    /// <summary>Ignores the end of the connection: a valid request counts even if the phone has left.</summary>
    private async Task<ResultMessage> UnlockAsync(UnlockMessage request, Nonce nonce, PhoneConnection connection)
    {
        var outcome = unlock.Execute(request, nonce);
        if (outcome != UnlockOutcome.Accepted)
        {
            log.Write($"Unlock request refused: {outcome}.");
            return outcome.ToResult();
        }

        _slots.Protect(connection);

        // Completes once the black screen and the blocking are gone: only then is "ok" true.
        if (await controller.UnlockByPhoneAsync().ConfigureAwait(false))
        {
            return outcome.ToResult();
        }

        log.Write($"Unlock request genuine, but without effect in state {controller.State}.");
        return new ResultMessage(ResultReason.NotLocked);
    }

    private async Task<ResultMessage> PairAsync(PairMessage request, Nonce nonce, PhoneConnection connection)
    {
        IPairingQuestion? question = null;
        PairingOutcome? outcome = null;
        try
        {
            outcome = await pair.ExecuteAsync(request, nonce, Ask, connection.Ended).ConfigureAwait(false);
            log.Write($"Pairing request: {outcome}.");
            return outcome.Value.ToResult();
        }
        finally
        {
            question?.Finish(outcome);
        }

        Task<bool> Ask(string code, string phoneName, CancellationToken cancellationToken)
        {
            _slots.Protect(connection);
            question = prompt.Ask(code, phoneName);
            return question.Answer;
        }
    }

    private async Task RefuseMalformedAsync(PhoneConnection connection)
    {
        log.Write("Unreadable phone request.");
        await connection.TrySendAsync(new ResultMessage(ResultReason.MalformedMessage), SendTimeout).ConfigureAwait(false);
    }

    private bool TryLoadPcId([NotNullWhen(true)] out PcId? pcId)
    {
        try
        {
            pcId = store.Load().PcId;
            return true;
        }
        catch (PairingStoreException exception)
        {
            log.Write($"Phone connection closed, configuration unreadable: {exception.Message}");
            pcId = null;
            return false;
        }
    }

    private void Close(PhoneConnection connection)
    {
        try
        {
            connection.Dispose();
        }
        catch (Exception exception)
        {
            log.Write($"Closing of a phone connection failed: {Describe(exception)}");
        }
    }

    private static PcLockState ToProtocol(LockState state) => state switch
    {
        LockState.Unlocked => PcLockState.Unlocked,
        LockState.Locked => PcLockState.Locked,
        _ => PcLockState.WindowsLocked,
    };

    /// <summary>Not the message: it could name the phone.</summary>
    private static string Describe(Exception exception) => $"{exception.GetType().Name} (0x{exception.HResult:X8})";
}
