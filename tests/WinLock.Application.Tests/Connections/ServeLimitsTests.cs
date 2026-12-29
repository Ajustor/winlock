using System.Text;
using WinLock.Application.Connections;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Connections;

/// <summary>Silent, slow, malicious or numerous phones.</summary>
public sealed class ServeLimitsTests : ServePhoneFixture
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASilentPhoneIsClosedWhenItsNonceExpires(bool ignoresCancellation)
    {
        var connection = await ConnectAsync(ignoresCancellation);

        Time.Advance(Nonce.Validity - TimeSpan.FromTicks(1));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(connection.Served.IsCompleted);

        Time.Advance(TimeSpan.FromTicks(1));
        await AssertEndsAsync(connection);
        Assert.Null(await connection.Phone.ReceiveAsync());
    }

    [Theory]
    [InlineData(new byte[] { 0, 0 })]
    [InlineData(new byte[] { 0, 0, 0, 10, (byte)'{' })]
    public async Task AFrameSentByInstalmentsDoesNotExtendTheDeadline(byte[] start)
    {
        var connection = await ConnectAsync();
        await connection.Phone.SendBytesAsync(start);
        Time.Advance(Nonce.Validity - Step);
        await connection.Phone.SendBytesAsync([0]);

        Time.Advance(Step);

        await AssertEndsAsync(connection);
    }

    [Fact]
    public async Task ARequestSentJustInTimeIsAccepted()
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync();
        Time.Advance(Nonce.Validity - TimeSpan.FromTicks(1));
        await connection.Phone.SendUnlockAsync();

        Assert.Equal("none", await connection.Phone.ReceiveReasonAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APhoneThatNeverTakesHelloIsClosed(bool ignoresCancellation)
    {
        var phone = new FakePhone(ignoresCancellation) { IsStuck = true };
        var served = Server.ServeAsync(phone.PcSide);

        await AdvanceUntilEndAsync(served, ServePhoneUseCase.SendTimeout + Step);

        Assert.True(phone.IsClosedByPc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APhoneThatNeverTakesTheAnswerIsClosedAndStillUnlocks(bool ignoresCancellation)
    {
        await Controller.LockAsync();
        var connection = await ConnectAsync(ignoresCancellation);
        connection.Phone.IsStuck = true;
        await connection.Phone.SendUnlockAsync();

        await AdvanceUntilEndAsync(
            connection.Served, ServePhoneUseCase.SendTimeout + ServePhoneUseCase.CloseTimeout + Step);

        Assert.True(connection.Phone.IsClosedByPc);
        Assert.Equal(LockState.Unlocked, Controller.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APhoneThatStaysAfterTheAnswerIsClosed(bool ignoresCancellation)
    {
        var connection = await ConnectAsync(ignoresCancellation);
        await connection.Phone.SendUnlockAsync();
        await connection.Phone.ReceiveReasonAsync();

        // The phone still has time to leave first: closing too early could discard the answer.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(connection.Phone.IsClosedByPc);

        await AdvanceUntilEndAsync(connection.Served, ServePhoneUseCase.CloseTimeout + Step);
        Assert.True(connection.Phone.IsClosedByPc);
    }

    [Fact]
    public async Task APhoneThatLeavesBeforeHelloIsForgotten()
    {
        var phone = new FakePhone();
        phone.Leave();

        await AssertEndsAsync(new Connected(phone, Server.ServeAsync(phone.PcSide)));
        Assert.Empty(Log.Messages);
    }

    [Theory]
    [InlineData("pas du JSON")]
    [InlineData("""{"type":"unlock"}""")]
    [InlineData("""{"type":"hello"}""")]
    [InlineData("""{"type":"pair","publicKey":"AA==","phoneName":null,"signature":"AA=="}""")]
    public async Task AnUnreadableMessageIsAnsweredThenClosed(string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var connection = await ConnectAsync();
        await connection.Phone.SendBytesAsync([0, 0, 0, (byte)body.Length, .. body]);

        Assert.Equal("malformedMessage", await connection.Phone.ReceiveReasonAsync());
        connection.Phone.Leave();
        await AssertEndsAsync(connection);
        Assert.False(Limiter.IsBlocked);
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0, 0, 0x10, 1 })]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF })]
    public async Task AnInvalidLengthIsAnsweredThenClosedAtOnce(byte[] header)
    {
        var connection = await ConnectAsync();
        await connection.Phone.SendBytesAsync(header);

        Assert.Equal("malformedMessage", await connection.Phone.ReceiveReasonAsync());
        await AssertEndsAsync(connection);
    }

    [Fact]
    public async Task ATruncatedFrameIsAnsweredIfThePhoneStillListens()
    {
        var connection = await ConnectAsync();
        await connection.Phone.SendBytesAsync([0, 0, 0, 10, 1]);
        connection.Phone.StopSending();

        Assert.Equal("malformedMessage", await connection.Phone.ReceiveReasonAsync());
        await AssertEndsAsync(connection);
    }

    [Fact]
    public async Task ATruncatedFrameOfAPhoneThatLeftIsForgotten()
    {
        var connection = await ConnectAsync();
        await connection.Phone.SendBytesAsync([0, 0, 0, 10, 1]);
        connection.Phone.Leave();

        await AssertEndsAsync(connection);
    }

    [Fact]
    public async Task SilentPhonesCannotKeepTheOwnerOut()
    {
        await Controller.LockAsync();
        var silent = new List<Connected>();
        for (var i = 0; i < 3 * ServePhoneUseCase.MaxConnections; i++)
        {
            silent.Add(await ConnectAsync());
        }

        Assert.Equal("none", await UnlockWithNewConnectionAsync());
        Assert.Equal(ServePhoneUseCase.MaxConnections - 1, silent.Count(connection => !connection.Served.IsCompleted));
    }

    [Fact]
    public async Task TheOldestSilentPhoneMakesRoom()
    {
        var connections = new List<Connected>();
        for (var i = 0; i < ServePhoneUseCase.MaxConnections; i++)
        {
            connections.Add(await ConnectAsync());
        }

        connections[1].Phone.Leave();
        await AssertEndsAsync(connections[1]);
        await ConnectAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(connections[0].Served.IsCompleted);

        await ConnectAsync();

        await AssertEndsAsync(connections[0]);
        Assert.False(connections[2].Served.IsCompleted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PhonesStuckOnHelloAlsoMakeRoom(bool ignoresCancellation)
    {
        await Controller.LockAsync();
        for (var i = 0; i < ServePhoneUseCase.MaxConnections; i++)
        {
            _ = Server.ServeAsync(new FakePhone(ignoresCancellation) { IsStuck = true }.PcSide);
        }

        Assert.Equal("none", await UnlockWithNewConnectionAsync());
    }

    [Fact]
    public async Task OnlyGenuineRequestsCanFillThePlacesAndNotForLong()
    {
        // Valid signatures whose answers are never taken: only the paired phone could do this.
        var stuck = new List<Connected>();
        for (var i = 0; i < ServePhoneUseCase.MaxConnections; i++)
        {
            var connection = await ConnectAsync();
            connection.Phone.IsStuck = true;
            await connection.Phone.SendUnlockAsync();
            stuck.Add(connection);
        }

        await WaitUntilAsync(() =>
            Log.Messages.Count(message => message.Contains("genuine", StringComparison.Ordinal)) == stuck.Count);
        var refused = new FakePhone();
        await AssertEndsAsync(new Connected(refused, Server.ServeAsync(refused.PcSide)));
        Assert.Null(await refused.ReceiveAsync());

        await AdvanceUntilEndAsync(
            Task.WhenAll(stuck.Select(connection => connection.Served)),
            ServePhoneUseCase.SendTimeout + ServePhoneUseCase.CloseTimeout + Step);
        Assert.Equal("notLocked", await UnlockWithNewConnectionAsync());
    }

    [Fact]
    public async Task ManySimultaneousPhonesUnlockOnlyOnce()
    {
        await Controller.LockAsync();
        var connections = new List<Connected>();
        for (var i = 0; i < ServePhoneUseCase.MaxConnections; i++)
        {
            connections.Add(await ConnectAsync());
        }

        var reasons = await Task.WhenAll(connections.Select(async connection =>
        {
            await connection.Phone.SendUnlockAsync();
            return await connection.Phone.ReceiveReasonAsync();
        }));

        Assert.Single(reasons, "none");
        Assert.Equal(reasons.Length - 1, reasons.Count(reason => reason == "notLocked"));
        Assert.Single(Journal.Calls, "screen.Hide");
    }

    [Fact]
    public async Task AFloodOfConnectionsLeavesTheServerUsable()
    {
        await Controller.LockAsync();
        await Parallel.ForAsync(0, 200, TestContext.Current.CancellationToken, async (i, cancellationToken) =>
        {
            var phone = new FakePhone(ignoresCancellation: i % 2 == 0) { IsStuck = i % 3 == 0 };
            _ = Server.ServeAsync(phone.PcSide);
            await Task.Delay(1, cancellationToken);
            if (i % 5 == 0)
            {
                phone.Leave();
            }
        });

        Assert.Equal("none", await UnlockWithNewConnectionAsync());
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
