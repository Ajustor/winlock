using WinLock.Application.Connections;
using WinLock.Application.Locking;
using WinLock.Application.Pairing;
using WinLock.Application.Presence;
using WinLock.Application.Tests.Fakes;
using WinLock.Application.Unlocking;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Connections;

/// <summary>The PC as the phone sees it: real use cases, simulated devices, clock moved by hand.</summary>
public abstract class ServePhoneFixture : IDisposable
{
    private protected readonly FakeTimeProvider Time = new();
    private protected readonly FakePairingStore Store = new() { Phone = TestVectors.Phone };
    private protected readonly EcdsaVerifier Verifier = new();
    private protected readonly CallJournal Journal = new();
    private protected readonly FakeEventLog Log = new();
    private protected readonly FakePairingPrompt Prompt = new();
    private protected readonly FakeWindowsSession Session;
    private protected readonly FailureLimiter Limiter;
    private protected readonly PairingWindow Window;
    private protected readonly LockController Controller;
    private protected readonly FakePhonePresence Presence = new();
    private protected readonly FakePhoneTransport Transport = new();
    private protected readonly PhoneWatcher Watcher;
    private protected readonly ServePhoneUseCase Server;

    protected ServePhoneFixture()
    {
        Session = new FakeWindowsSession(Journal);
        Limiter = new FailureLimiter(Time);
        Window = new PairingWindow(Time);
        Controller = new LockController(
            new FakeLockScreen(Journal),
            new FakeInputBlocker(Journal),
            Session,
            new FakePowerManager(Journal),
            new FakeGuardianLink(Journal),
            Window,
            Log);
        Watcher = new PhoneWatcher(Controller, Store, Presence, Transport, Time, Log);
        Server = new ServePhoneUseCase(
            Store,
            new UnlockUseCase(Store, Verifier, Limiter),
            new PhoneLockUseCase(Store, Verifier),
            new PairPhoneUseCase(Store, Verifier, Limiter, Window),
            Controller,
            Watcher,
            Prompt,
            "PC-DE-TEST",
            Time,
            Log);
    }

    public void Dispose()
    {
        Watcher.Dispose();
        Controller.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Connects and waits for <c>hello</c>: from there, every deadline is running.</summary>
    private protected async Task<Connected> ConnectAsync(bool ignoresCancellation = false)
    {
        var phone = new FakePhone(ignoresCancellation);
        var served = Server.ServeAsync(phone.PcSide);
        await phone.ReceiveHelloAsync();
        return new Connected(phone, served);
    }

    private protected static async Task AssertEndsAsync(Connected connection)
    {
        await connection.Served.WaitAsync(FakePhone.Patience);
        Assert.True(connection.Phone.IsClosedByPc);
    }

    /// <summary>
    /// Moves the clock by small steps, since a deadline may start slightly later than what the test
    /// has observed, until the connection ends.
    /// </summary>
    private protected async Task AdvanceUntilEndAsync(Task served, TimeSpan limit)
    {
        var step = TimeSpan.FromMilliseconds(250);
        var elapsed = TimeSpan.Zero;
        // Twice the limit: on a slow machine, the clock may run ahead of the timers.
        while (!served.IsCompleted && elapsed < 2 * limit)
        {
            Time.Advance(step);
            elapsed += step;
            await Task.WhenAny(served, Task.Delay(20));
        }

        Assert.True(served.IsCompleted, $"Still open after {elapsed}.");
        await served;
    }

    private protected Task<string> UnlockWithNewConnectionAsync() => RequestAsync(phone => phone.SendUnlockAsync());

    private protected Task<string> LockWithNewConnectionAsync() => RequestAsync(phone => phone.SendLockAsync());

    private protected async Task<string> RequestAsync(Func<FakePhone, Task> send)
    {
        var connection = await ConnectAsync();
        await send(connection.Phone);
        var reason = await connection.Phone.ReceiveReasonAsync();
        connection.Phone.Leave();
        await AssertEndsAsync(connection);
        return reason;
    }

    private protected sealed record Connected(FakePhone Phone, Task Served);
}
