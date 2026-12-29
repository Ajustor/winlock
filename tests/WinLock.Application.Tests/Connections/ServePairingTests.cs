using WinLock.Application.Connections;
using WinLock.Application.Pairing;
using WinLock.Application.Tests.Fakes;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Connections;

public sealed class ServePairingTests : ServePhoneFixture
{
    private const string PhoneName = "Téléphone";

    public ServePairingTests() => Store.Phone = null;

    [Fact]
    public async Task AConfirmedPhoneIsPairedThenUnlocks()
    {
        var (connection, question) = await RequestAsync();
        Assert.Equal(PhoneName, question.PhoneName);
        Assert.Equal(CodeShownBy(connection.Phone), question.Code);
        Assert.Null(Store.Phone);

        question.Answer(true);

        Assert.Equal("none", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(PairingOutcome.Paired, await question.FinishedAsync());
        Assert.False(Window.IsOpen);
        connection.Phone.Leave();
        await AssertEndsAsync(connection);

        Assert.Equal(TestVectors.Address, Store.Phone!.Address);
        Assert.Equal("none", await LockWithNewConnectionAsync());
        Assert.Equal("none", await UnlockWithNewConnectionAsync());
    }

    [Fact]
    public async Task ARefusalClosesTheWindowAndStoresNothing()
    {
        var (connection, question) = await RequestAsync();

        question.Answer(false);

        Assert.Equal("pairingRejected", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(PairingOutcome.Rejected, await question.FinishedAsync());
        Assert.Null(Store.Phone);
        Assert.False(Window.IsOpen);
    }

    [Fact]
    public async Task WithoutTheWindowNothingIsAsked()
    {
        var connection = await ConnectAsync();
        await connection.Phone.SendPairAsync(PhoneName);

        Assert.Equal("pairingClosed", await connection.Phone.ReceiveReasonAsync());
        Assert.False(Prompt.WasAsked);
    }

    [Fact]
    public async Task LockingCancelsThePairing()
    {
        var (connection, question) = await RequestAsync();

        await Controller.LockAsync();

        Assert.Equal("pairingClosed", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(PairingOutcome.WindowClosed, await question.FinishedAsync());
        question.Answer(true);
        connection.Phone.Leave();
        await AssertEndsAsync(connection);
        Assert.Null(Store.Phone);
        Assert.Equal(LockState.Locked, Controller.State);
    }

    [Fact]
    public async Task TheAnswerMayComeUntilTheEndOfTheWindow()
    {
        var (connection, question) = await RequestAsync();
        Time.Advance(PairingWindow.Duration - TimeSpan.FromTicks(1));

        question.Answer(true);

        Assert.Equal("none", await connection.Phone.ReceiveReasonAsync());
    }

    [Fact]
    public async Task TheEndOfTheWindowEndsTheQuestion()
    {
        var (connection, question) = await RequestAsync();

        Time.Advance(PairingWindow.Duration);

        Assert.Equal("pairingClosed", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(PairingOutcome.WindowClosed, await question.FinishedAsync());
        Assert.Null(Store.Phone);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APhoneThatLeavesDuringTheQuestionCanTryAgain(bool ignoresCancellation)
    {
        var (connection, question) = await RequestAsync(ignoresCancellation);

        connection.Phone.Leave();

        Assert.Null(await question.FinishedAsync());
        await AssertEndsAsync(connection);
        Assert.True(Window.IsOpen);
        Assert.Null(Store.Phone);

        // Too late: this answer was about a connection that no longer exists.
        question.Answer(true);
        Assert.Null(Store.Phone);

        var retry = await ConnectAsync();
        await retry.Phone.SendPairAsync(PhoneName);
        (await Prompt.NextAsync()).Answer(true);
        Assert.Equal("none", await retry.Phone.ReceiveReasonAsync());
    }

    [Fact]
    public async Task APhoneThatKeepsTalkingDuringTheQuestionIsSentAway()
    {
        var (connection, question) = await RequestAsync();

        await connection.Phone.SendBytesAsync([0]);

        Assert.Null(await question.FinishedAsync());
        await AssertEndsAsync(connection);
        Assert.Null(Store.Phone);
    }

    [Fact]
    public async Task APairedPhoneThatMissesTheAnswerStaysPaired()
    {
        var (connection, question) = await RequestAsync();
        connection.Phone.IsStuck = true;

        question.Answer(true);

        Assert.Equal(PairingOutcome.Paired, await question.FinishedAsync());
        await AdvanceUntilEndAsync(connection.Served, TimeSpan.FromSeconds(8));
        Assert.NotNull(Store.Phone);
    }

    [Fact]
    public async Task AFailedSaveIsReportedOnBothSides()
    {
        Store.SaveFails = true;
        var (connection, question) = await RequestAsync();

        question.Answer(true);

        Assert.Equal("internalError", await connection.Phone.ReceiveReasonAsync());
        Assert.Equal(PairingOutcome.StoreUnavailable, await question.FinishedAsync());
    }

    [Fact]
    public async Task OnlyOneQuestionAtATime()
    {
        var (_, question) = await RequestAsync();
        var other = await ConnectAsync();
        await other.Phone.SendPairAsync("Autre");

        Assert.Equal("pairingClosed", await other.Phone.ReceiveReasonAsync());
        Assert.False(Prompt.WasAsked);

        question.Answer(true);
        Assert.Equal(PairingOutcome.Paired, await question.FinishedAsync());
    }

    [Fact]
    public async Task OtherPhonesCannotInterruptTheQuestion()
    {
        var (connection, question) = await RequestAsync();
        for (var i = 0; i < 3 * ServePhoneUseCase.MaxConnections; i++)
        {
            await ConnectAsync();
        }

        question.Answer(true);

        Assert.Equal("none", await connection.Phone.ReceiveReasonAsync());
    }

    [Fact]
    public async Task AnInvalidRequestIsRefusedWithoutAQuestion()
    {
        await Controller.OpenPairingAsync();
        var connection = await ConnectAsync();
        await connection.Phone.SendAsync(new
        {
            type = "pair",
            publicKey = TestVectors.PublicKey,
            lockPublicKey = TestVectors.LockPublicKey,
            phoneName = PhoneName,
            signature = new byte[] { 1 },
        });
        Assert.Equal("invalidSignature", await connection.Phone.ReceiveReasonAsync());

        connection = await ConnectAsync();
        await connection.Phone.SendPairAsync("a\nb");
        Assert.Equal("malformedMessage", await connection.Phone.ReceiveReasonAsync());

        Assert.False(Prompt.WasAsked);
        Assert.True(Window.IsOpen);
    }

    private static string CodeShownBy(FakePhone phone) =>
        PairingCode.Derive(
            TestVectors.PublicKey,
            TestVectors.LockPublicKey,
            TestVectors.PcId,
            new Nonce(phone.Nonce, TimeProvider.System));

    private async Task<(Connected Connection, FakePairingPrompt.Question Question)> RequestAsync(
        bool ignoresCancellation = false)
    {
        Assert.True(await Controller.OpenPairingAsync());
        var connection = await ConnectAsync(ignoresCancellation);
        await connection.Phone.SendPairAsync(PhoneName);
        return (connection, await Prompt.NextAsync());
    }
}
