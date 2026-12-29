using System.Diagnostics.CodeAnalysis;
using WinLock.Application.Locking;
using WinLock.Application.Pairing;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Application.Protocol;
using WinLock.Application.Unlocking;
using WinLock.Domain;

namespace WinLock.Application.Connections;

/// <summary>
/// Handles the connections of phones: <c>hello</c>, one request, its <c>result</c>, then the end. One
/// instance serves every connection. Logs never contain what the phone sent.
/// </summary>
/// <param name="store">Identity of this PC, and address of the phone.</param>
/// <param name="unlock">Decides on unlock requests.</param>
/// <param name="phoneLock">Decides on lock requests.</param>
/// <param name="pair">Decides on pairing requests.</param>
/// <param name="controller">State of the lock, and the only way to change it.</param>
/// <param name="watcher">Told when a phone connects and proves its key.</param>
/// <param name="prompt">Asks the PC user to compare the codes.</param>
/// <param name="pcName">Displayed by the phone.</param>
/// <param name="time">Clock.</param>
/// <param name="log">Diagnostic log.</param>
public sealed class ServePhoneUseCase(
    IPairingStore store,
    UnlockUseCase unlock,
    PhoneLockUseCase phoneLock,
    PairPhoneUseCase pair,
    LockController controller,
    PhoneWatcher watcher,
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

    /// <summary>Longest wait for Windows to confirm its lock, when the one of the phone has failed.</summary>
    public static readonly TimeSpan ProtectionTimeout = TimeSpan.FromSeconds(5);

    private readonly ConnectionSlots _slots = new(MaxConnections);

    /// <summary>
    /// Serves one connection until its end, then closes it. Never throws: a phone must not be able to
    /// end the process that protects the session.
    /// </summary>
    public async Task ServeAsync(PhoneLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        var connection = new PhoneConnection(link.Stream, time);
        watcher.OnConnected();
        try
        {
            if (!_slots.TryEnter(connection))
            {
                log.Write("Phone connection refused: too many at once.");
                return;
            }

            await ConverseAsync(connection, link.Address).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            log.Write($"Phone connection failed: {Describe(exception)}");
        }
        finally
        {
            _slots.Leave(connection);
            Close(connection);
            watcher.OnDisconnected();
        }
    }

    private async Task ConverseAsync(PhoneConnection connection, BluetoothAddress address)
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
        else if (await HandleAsync(request, nonce, connection, address).ConfigureAwait(false) is { } result
            && !await connection.TrySendAsync(result, SendTimeout).ConfigureAwait(false))
        {
            log.Write("The phone left before the answer.");
        }

        await connection.WaitForEndAsync(CloseTimeout).ConfigureAwait(false);
    }

    /// <summary>Returns null if there is nobody left to answer to.</summary>
    private async Task<ResultMessage?> HandleAsync(
        PhoneMessage request, Nonce nonce, PhoneConnection connection, BluetoothAddress address)
    {
        try
        {
            return request switch
            {
                UnlockMessage message => await UnlockAsync(message, nonce, connection, address).ConfigureAwait(false),
                LockMessage message => await LockAsync(message, nonce, connection, address).ConfigureAwait(false),
                PairMessage message => await PairAsync(message, nonce, connection, address).ConfigureAwait(false),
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
    private async Task<ResultMessage> UnlockAsync(
        UnlockMessage request, Nonce nonce, PhoneConnection connection, BluetoothAddress address)
    {
        var outcome = unlock.Execute(request, nonce);
        if (outcome != UnlockOutcome.Accepted)
        {
            log.Write($"Unlock request refused: {outcome}.");
            return outcome.ToResult();
        }

        _slots.Protect(connection);

        // Completes once the black screen and the blocking are gone: only then is "ok" true.
        var isUnlocked = await controller.UnlockByPhoneAsync().ConfigureAwait(false);
        Recognise(request.KeyId, address);
        if (isUnlocked)
        {
            return outcome.ToResult();
        }

        log.Write($"Unlock request genuine, but without effect in state {controller.State}.");
        return new ResultMessage(ResultReason.NotLocked);
    }

    /// <summary>Ignores the end of the connection: a valid request counts even if the phone has left.</summary>
    private async Task<ResultMessage> LockAsync(
        LockMessage request, Nonce nonce, PhoneConnection connection, BluetoothAddress address)
    {
        var outcome = phoneLock.Execute(request, nonce);
        if (outcome != PhoneLockOutcome.Accepted)
        {
            log.Write($"Lock request refused: {outcome}.");
            return outcome.ToResult();
        }

        _slots.Protect(connection);
        var isProtected = await controller.LockAsync().ConfigureAwait(false) || await IsProtectedAsync().ConfigureAwait(false);
        Recognise(request.KeyId, address);
        log.Write($"Lock request genuine. State: {controller.State}{(isProtected ? "" : ", not confirmed")}.");
        return isProtected ? outcome.ToResult() : new ResultMessage(ResultReason.InternalError);
    }

    /// <summary>The PC was already locked, or Windows was asked instead: "ok" is true once it has confirmed.</summary>
    private async Task<bool> IsProtectedAsync()
    {
        try
        {
            return await controller.WaitUntilProtectedAsync().WaitAsync(ProtectionTimeout, time).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// To call once a signature was accepted and has had its effect. The answer to the phone does not
    /// depend on it.
    /// </summary>
    private void Recognise(byte[] keyId, BluetoothAddress address)
    {
        try
        {
            store.SaveAddress(keyId, address);
        }
        catch (Exception exception)
        {
            log.Write($"The address of the phone could not be saved: {Describe(exception)}");
        }

        watcher.OnAuthenticated();
    }

    private async Task<ResultMessage> PairAsync(
        PairMessage request, Nonce nonce, PhoneConnection connection, BluetoothAddress address)
    {
        IPairingQuestion? question = null;
        PairingOutcome? outcome = null;
        try
        {
            outcome = await pair.ExecuteAsync(request, nonce, address, Ask, connection.Ended)
                .ConfigureAwait(false);
            if (outcome == PairingOutcome.Paired)
            {
                watcher.OnAuthenticated();
            }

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
