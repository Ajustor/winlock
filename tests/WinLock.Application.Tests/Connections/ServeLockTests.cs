using System.Security.Cryptography;
using WinLock.Application.Connections;
using WinLock.Application.Ports;
using WinLock.Application.Presence;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Connections;

/// <summary>Lock requests, and what a signature teaches about the phone.</summary>
public sealed class ServeLockTests : ServePhoneFixture
{
    [Fact]
    public async Task ThePhoneLocksWithoutAnyQuestion()
    {
        Assert.Equal("none", await LockWithNewConnectionAsync());

        Assert.Equal(LockState.Locked, Controller.State);
        Assert.Contains("screen.Show", Journal.Calls);
        Assert.False(Prompt.WasAsked);
    }

    [Fact]
    public async Task LockingAgainIsAcceptedAndChangesNothing()
    {
        await Controller.LockAsync();
        Journal.Clear();

        Assert.Equal("none", await LockWithNewConnectionAsync());

        Assert.Empty(Journal.Calls);
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task WindowsAlreadyLockedIsAccepted()
    {
        Session.RaiseLocked();
        await Controller.DrainAsync();

        Assert.Equal("none", await LockWithNewConnectionAsync());

        Assert.Equal(LockState.WindowsLocked, Controller.State);
        Assert.Empty(Journal.Calls.Except(["input.Unblock"]));
    }

    [Fact]
    public async Task AfterAFailureOkWaitsForWindows()
    {
        Journal.Fail("screen.Show");
        var connection = await ConnectAsync();
        await connection.Phone.SendLockAsync();
        var reason = connection.Phone.ReceiveReasonAsync();
        await WaitUntilAsync(() => Journal.Calls.Contains("power.KeepAwake"));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(reason.IsCompleted);

        Session.RaiseLocked();

        Assert.Equal("none", await reason);
        Assert.Equal(LockState.WindowsLocked, Controller.State);
    }

    [Fact]
    public async Task IfWindowsNeverConfirmsThePhoneIsTold()
    {
        Journal.Fail("screen.Show");
        var connection = await ConnectAsync();
        await connection.Phone.SendLockAsync();
        var reason = connection.Phone.ReceiveReasonAsync();
        while (!reason.IsCompleted)
        {
            Time.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal("internalError", await reason);
        Assert.Contains("session.RequestLock", Journal.Calls);
    }

    [Fact]
    public async Task AnApplicationThatQuitsDoesNotPretendToLock()
    {
        await Controller.StopAsync();

        Assert.Equal("internalError", await LockWithNewConnectionAsync());
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACompleteRequestLocksEvenIfThePhoneLeaves(bool duringTheCheck)
    {
        var connection = await ConnectAsync();
        if (duringTheCheck)
        {
            Verifier.DuringVerify = connection.Phone.Leave;
        }

        await connection.Phone.SendLockAsync();
        if (!duringTheCheck)
        {
            connection.Phone.Leave();
        }

        await AssertEndsAsync(connection);
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task KeysAreNotInterchangeable()
    {
        await AssertRefusedAsync("unknownKey", phone => phone.LockRequest(TestVectors.KeyId, TestVectors.PrivateKey));
        await AssertRefusedAsync("unknownKey", phone => phone.LockRequest(TestVectors.KeyId, TestVectors.LockPrivateKey));
        await AssertRefusedAsync("invalidSignature", phone => phone.LockRequest(TestVectors.LockKeyId, TestVectors.PrivateKey));
        Assert.Equal(LockState.Unlocked, Controller.State);

        await Controller.LockAsync();
        await AssertRefusedAsync("unknownKey", phone => phone.UnlockRequest(TestVectors.LockKeyId, TestVectors.LockPrivateKey));
        await AssertRefusedAsync("unknownKey", phone => phone.UnlockRequest(TestVectors.LockKeyId, TestVectors.PrivateKey));
        await AssertRefusedAsync("invalidSignature", phone => phone.UnlockRequest(TestVectors.KeyId, TestVectors.LockPrivateKey));
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task ThePairingOfTheLockKeyCannotBeSignedByItself()
    {
        await Controller.OpenPairingAsync();

        // The key that only locks tries to become the one that unlocks, in both places.
        await AssertRefusedAsync("invalidSignature", _ => new
        {
            type = "pair",
            publicKey = TestVectors.LockPublicKey,
            lockPublicKey = TestVectors.LockPublicKey,
            phoneName = "Téléphone",
            signature = TestVectors.LockSignature,
        });
        Assert.False(Prompt.WasAsked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyCannotChangeItsUseByPairingAgain(bool isLockKeyPromoted)
    {
        await Controller.OpenPairingAsync();
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var otherPublicKey = other.ExportSubjectPublicKeyInfo();
        var publicKey = isLockKeyPromoted ? TestVectors.LockPublicKey : otherPublicKey;
        var lockPublicKey = isLockKeyPromoted ? otherPublicKey : TestVectors.PublicKey;
        var privateKey = isLockKeyPromoted ? TestVectors.LockPrivateKey : other.ExportPkcs8PrivateKey();

        // The signature is right: only the use of the keys is not.
        await AssertRefusedAsync("invalidSignature", phone => phone.PairRequest(publicKey, lockPublicKey, privateKey));

        Assert.False(Prompt.WasAsked);
        Assert.True(Window.IsOpen);
        Assert.Equal(TestVectors.KeyId, Store.Phone!.KeyId);
    }

    [Fact]
    public async Task APhonePairedBeforeTheLockKeyIsToldSo()
    {
        Assert.True(PairedPhone.TryCreate(TestVectors.PublicKey, "Ancien", out var phone));
        Store.Phone = phone;

        Assert.Equal("unknownKey", await LockWithNewConnectionAsync());

        await Controller.LockAsync();
        Assert.Equal("none", await UnlockWithNewConnectionAsync());
    }

    [Fact]
    public async Task LockFailuresAreNotCountedAndTheBlockDoesNotPreventLocking()
    {
        for (var i = 0; i < 2 * FailureLimiter.MaxFailures; i++)
        {
            await AssertRefusedAsync(
                "invalidSignature", phone => phone.LockRequest(TestVectors.LockKeyId, TestVectors.PrivateKey));
        }

        Assert.False(Limiter.IsBlocked);
        for (var i = 0; i < FailureLimiter.MaxFailures; i++)
        {
            Limiter.RecordFailure();
        }

        Assert.Equal("none", await LockWithNewConnectionAsync());
        Assert.True(Limiter.IsBlocked);
        Assert.Equal("tooManyFailures", await UnlockWithNewConnectionAsync());
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("unlock")]
    [InlineData("unlock without effect")]
    public async Task TheAddressIsLearntFromTheFirstValidSignatureOnly(string request)
    {
        await AssertRefusedAsync("invalidSignature", phone => phone.LockRequest(TestVectors.LockKeyId, TestVectors.PrivateKey));
        if (request == "unlock")
        {
            await Controller.LockAsync();
        }

        await (request == "lock" ? LockWithNewConnectionAsync() : UnlockWithNewConnectionAsync());
        Assert.Equal(TestVectors.Address, Store.Phone!.Address);

        var elsewhere = new FakePhone { Address = new BluetoothAddress(7) };
        var served = Server.ServeAsync(elsewhere.PcSide);
        await elsewhere.ReceiveHelloAsync();
        await elsewhere.SendLockAsync();
        Assert.Equal("none", await elsewhere.ReceiveReasonAsync());
        elsewhere.Leave();
        await AssertEndsAsync(new Connected(elsewhere, served));
        Assert.Equal(TestVectors.Address, Store.Phone!.Address);
        Assert.DoesNotContain(
            Log.Messages, message => message.Contains(TestVectors.Address.ToHex(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnAddressThatCannotBeSavedDoesNotPreventUnlocking()
    {
        await Controller.LockAsync();
        Store.SaveFails = true;

        Assert.Equal("none", await UnlockWithNewConnectionAsync());
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockingWithThePhoneCountsAsItsFirstAnswer(bool withThePhone)
    {
        Presence.Result = PhoneProbe.Missed;
        await Controller.LockAsync();
        if (withThePhone)
        {
            Assert.Equal("none", await UnlockWithNewConnectionAsync());
        }
        else
        {
            Session.RaiseSecureDesktop();
            Session.RaiseLocked();
            Session.RaiseUnlocked();
            await Controller.DrainAsync();
            Store.Phone = Store.Phone!.WithAddress(TestVectors.Address);
        }

        Assert.Equal(LockState.Unlocked, Controller.State);
        Watcher.Start();
        for (var i = 1; i <= PhoneWatcher.MaxMisses + 1; i++)
        {
            await WaitUntilAsync(() => Presence.Probes.Count >= i || Controller.State == LockState.Locked);
            await Task.Delay(20, TestContext.Current.CancellationToken);
            Time.Advance(PhoneWatcher.Period);
        }

        await Controller.DrainAsync();
        Assert.Equal(withThePhone ? LockState.Locked : LockState.Unlocked, Controller.State);
    }

    [Fact]
    public async Task ASilentConnectionHoldsBackTheProbesNoLongerThanItsLimit()
    {
        Store.Phone = Store.Phone!.WithAddress(TestVectors.Address);
        var connection = await ConnectAsync();
        Watcher.Start();
        await AdvanceUntilEndAsync(connection.Served, Nonce.Validity);

        await AdvanceUntilEndAsync(WaitUntilAsync(() => Presence.Probes.Count > 0), PhoneWatcher.Period);
    }

    private async Task AssertRefusedAsync(string expected, Func<FakePhone, object> request)
    {
        Assert.Equal(expected, await RequestAsync(phone => phone.SendAsync(request(phone))));
        Assert.Null(Store.Phone?.Address);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var stop = new CancellationTokenSource(FakePhone.Patience);
        while (!condition())
        {
            await Task.Delay(5, stop.Token);
        }
    }
}
