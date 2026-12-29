using WinLock.Application.Connections;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Connections;

public sealed class ServeUnlockTests : ServePhoneFixture
{
    [Fact]
    public async Task HelloDescribesThePcAndItsState()
    {
        var phone = new FakePhone();
        var served = Server.ServeAsync(phone.PcSide);
        var hello = await phone.ReceiveHelloAsync();

        Assert.Equal(1, (int)hello["version"]!);
        Assert.Equal("PC-DE-TEST", (string)hello["pcName"]!);
        Assert.Equal(TestVectors.PcIdBytes, Convert.FromBase64String((string)hello["pcId"]!));
        Assert.Equal("unlocked", (string)hello["state"]!);
        phone.Leave();
        await AssertEndsAsync(new Connected(phone, served));

        await Controller.LockAsync();
        Assert.Equal("locked", await ReadStateAsync());

        Session.RaiseSecureDesktop();
        await Controller.DrainAsync();
        Assert.Equal("windowsLocked", await ReadStateAsync());
    }

    [Fact]
    public async Task EveryConnectionHasItsOwnNonce()
    {
        var first = await ConnectAsync();
        var second = await ConnectAsync();

        Assert.NotEqual(first.Phone.Nonce, second.Phone.Nonce);
    }

    [Fact]
    public async Task ReadingTheStateLeavesNoTrace()
    {
        var connection = await ConnectAsync();
        connection.Phone.Leave();

        await AssertEndsAsync(connection);
        Assert.Empty(Log.Messages);
    }

    [Fact]
    public async Task ThePhoneUnlocks()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        await connection.Phone.SendUnlockAsync();

        Assert.Equal("none", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(LockState.Unlocked, Controller.State);

        connection.Phone.Leave();
        await AssertEndsAsync(connection);
    }

    [Fact]
    public async Task OkIsSentOnlyOnceTheScreenAndTheInputAreFree()
    {
        await Controller.LockAsync();
        using var hiding = new ManualResetEventSlim();
        using var hide = new ManualResetEventSlim();
        Journal.During["screen.Hide"] = () =>
        {
            hiding.Set();
            hide.Wait(FakePhone.Patience);
        };
        var connection = await ConnectAsync();
        await connection.Phone.SendUnlockAsync();
        var reason = connection.Phone.ReceiveReasonAsync();
        Assert.True(hiding.Wait(FakePhone.Patience, TestContext.Current.CancellationToken));

        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(reason.IsCompleted);

        hide.Set();
        Assert.Equal("none", await reason);
        Assert.Contains("input.Unblock", Journal.Calls);
    }

    [Fact]
    public async Task AGenuineRequestStillUnlocksWhenThePhoneLeavesAtOnce()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        await connection.Phone.SendUnlockAsync();
        connection.Phone.Leave();

        await AssertEndsAsync(connection);
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Fact]
    public async Task AGenuineRequestStillUnlocksWhenThePhoneLeavesDuringTheCheck()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        Verifier.DuringVerify = connection.Phone.Leave;
        await connection.Phone.SendUnlockAsync();

        await AssertEndsAsync(connection);
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Fact]
    public async Task AGenuineRequestStillUnlocksWhenItsPlaceIsTakenDuringTheCheck()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        Verifier.DuringVerify = () =>
        {
            for (var i = 0; i < ServePhoneUseCase.MaxConnections; i++)
            {
                _ = Server.ServeAsync(new FakePhone().PcSide);
            }
        };
        await connection.Phone.SendUnlockAsync();

        await AssertEndsAsync(connection);
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Fact]
    public async Task WhenNothingIsLockedTheAnswerIsNotLocked()
    {
        Assert.Equal("notLocked", await UnlockWithNewConnectionAsync());
        Assert.Empty(Journal.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePhoneCannotOpenWindows(bool isConfirmed)
    {
        await Controller.LockAsync();
        Session.RaiseSecureDesktop();
        if (isConfirmed)
        {
            Session.RaiseLocked();
        }

        await Controller.DrainAsync();

        Assert.Equal("notLocked", await UnlockWithNewConnectionAsync());
        Assert.Equal(LockState.WindowsLocked, Controller.State);
        Assert.DoesNotContain("screen.Hide", Journal.Calls);
    }

    [Fact]
    public async Task NotLockedIsNotAFailureAndClearsTheFailuresLikeAnyGenuineSignature()
    {
        for (var i = 0; i < FailureLimiter.MaxFailures + 1; i++)
        {
            Assert.Equal("notLocked", await UnlockWithNewConnectionAsync());
        }

        await FailAsync(FailureLimiter.MaxFailures - 1);
        Assert.Equal("notLocked", await UnlockWithNewConnectionAsync());
        await FailAsync(FailureLimiter.MaxFailures - 1);

        Assert.False(Limiter.IsBlocked);
    }

    [Fact]
    public async Task FailuresAddUpAcrossConnectionsThenBlock()
    {
        await Controller.LockAsync();
        await FailAsync(FailureLimiter.MaxFailures);

        Assert.Equal("tooManyFailures", await UnlockWithNewConnectionAsync());
        Assert.Equal(LockState.Locked, Controller.State);

        Time.Advance(FailureLimiter.BlockDuration);
        Assert.Equal("none", await UnlockWithNewConnectionAsync());
    }

    [Fact]
    public async Task ARequestSignedForAnotherConnectionIsRefused()
    {
        await Controller.LockAsync();
        var first = await ConnectAsync();
        var second = await ConnectAsync();

        await second.Phone.SendAsync(first.Phone.UnlockRequest());

        Assert.Equal("invalidSignature", await second.Phone.ReceiveReasonAsync());
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task OnlyOneAttemptPerConnection()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        await SendBadSignatureAsync(connection.Phone);
        Assert.Equal("invalidSignature", await connection.Phone.ReceiveReasonAsync());

        await connection.Phone.SendUnlockAsync();

        await AssertEndsAsync(connection);
        Assert.Null(await connection.Phone.ReceiveAsync());
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task AnotherPhoneIsRefused()
    {
        await Controller.LockAsync();
        Store.Phone = null;
        Assert.Equal("notPaired", await UnlockWithNewConnectionAsync());

        Assert.True(PairedPhone.TryCreate([1, 2, 3], "Autre", out var other));
        Store.Phone = other;
        Assert.Equal("unknownKey", await UnlockWithNewConnectionAsync());
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task AnUnreadableConfigurationIsAnInternalError()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        Store.LoadFails = true;
        await connection.Phone.SendUnlockAsync();

        Assert.Equal("internalError", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task WithoutAnIdentityTheConnectionIsClosedWithoutHello()
    {
        Store.LoadFails = true;
        var phone = new FakePhone();

        await AssertEndsAsync(new Connected(phone, Server.ServeAsync(phone.PcSide)));

        Assert.Null(await phone.ReceiveAsync());
        Assert.Single(Log.Messages);
    }

    [Fact]
    public async Task AnUnexpectedErrorIsReportedToThePhoneAndUnlocksNothing()
    {
        await Controller.LockAsync();
        Verifier.DuringVerify = () => throw new InvalidOperationException("secret detail");
        var connection = await ConnectAsync();
        await connection.Phone.SendUnlockAsync();

        Assert.Equal("internalError", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(LockState.Locked, Controller.State);
        Assert.DoesNotContain(Log.Messages, message => message.Contains("secret detail", StringComparison.Ordinal));
    }

    private async Task FailAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var connection = await ConnectAsync();
            await SendBadSignatureAsync(connection.Phone);
            Assert.Equal("invalidSignature", await connection.Phone.ReceiveReasonAsync());
            connection.Phone.Leave();
            await AssertEndsAsync(connection);
        }
    }

    private static Task SendBadSignatureAsync(FakePhone phone) =>
        phone.SendAsync(new { type = "unlock", keyId = TestVectors.KeyId, signature = new byte[] { 1, 2, 3 } });

    private async Task<string> ReadStateAsync()
    {
        var phone = new FakePhone();
        var served = Server.ServeAsync(phone.PcSide);
        var state = (string)(await phone.ReceiveHelloAsync())["state"]!;
        phone.Leave();
        await AssertEndsAsync(new Connected(phone, served));
        return state;
    }
}
