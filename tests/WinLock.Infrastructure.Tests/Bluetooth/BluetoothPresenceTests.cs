using Windows.Devices.Bluetooth;
using WinLock.Application.Ports;
using WinLock.Domain;
using WinLock.Infrastructure.Bluetooth;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Bluetooth;

/// <summary>« The phone did not answer » against « the PC could not ask », with a simulated Windows.</summary>
public sealed class BluetoothPresenceTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly MemoryLog _log = new();
    private readonly FakeQuery _query = new();
    private readonly BluetoothPresence _presence;

    public BluetoothPresenceTests() => _presence = new BluetoothPresence(_query, _time, _log);

    [Theory]
    [InlineData(BluetoothError.Success, PhoneProbe.Answered)]
    [InlineData(BluetoothError.RadioNotAvailable, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.ResourceInUse, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.DeviceNotConnected, PhoneProbe.Missed)]
    [InlineData(BluetoothError.OtherError, PhoneProbe.Missed)]
    [InlineData(BluetoothError.DisabledByPolicy, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.NotSupported, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.DisabledByUser, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.ConsentRequired, PhoneProbe.Inconclusive)]
    [InlineData(BluetoothError.TransportNotSupported, PhoneProbe.Inconclusive)]
    [InlineData((BluetoothError)99, PhoneProbe.Inconclusive)]
    public async Task EveryErrorHasItsMeaning(BluetoothError error, PhoneProbe expected)
    {
        _query.Reply = () => new PhoneReply(error, 3, IsConnected: true);

        Assert.Equal(expected, await ProbeAsync());
    }

    [Theory]
    [InlineData(0, false, PhoneProbe.Missed)]
    [InlineData(0, true, PhoneProbe.Answered)]
    [InlineData(1, false, PhoneProbe.Answered)]
    public async Task ASuccessMustShowSomethingThatComesFromThePhone(int services, bool isConnected, PhoneProbe expected)
    {
        _query.Reply = () => new PhoneReply(BluetoothError.Success, services, isConnected);

        Assert.Equal(expected, await ProbeAsync());
    }

    [Theory]
    [InlineData(0x8007048F, PhoneProbe.Missed)]
    [InlineData(0x8007274C, PhoneProbe.Missed)]
    [InlineData(0x80070079, PhoneProbe.Missed)]
    [InlineData(0x800705B4, PhoneProbe.Missed)]
    [InlineData(0x800710DF, PhoneProbe.Inconclusive)]
    [InlineData(0x80070490, PhoneProbe.Inconclusive)]
    [InlineData(0x80070005, PhoneProbe.Inconclusive)]
    [InlineData(0x80004005, PhoneProbe.Inconclusive)]
    public async Task OnlyDocumentedTimeoutsAreMissesAmongTheExceptions(uint code, PhoneProbe expected)
    {
        _query.Reply = () => throw new InvalidOperationException("name of a device") { HResult = (int)code };

        Assert.Equal(expected, await ProbeAsync());
        Assert.DoesNotContain("name of a device", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancellationByWindowsIsNotAMiss()
    {
        _query.Reply = () => throw new OperationCanceledException();

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
    }

    [Fact]
    public async Task APhoneNoLongerPairedInWindowsIsNotAMiss()
    {
        _query.Reply = () => null;

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
    }

    [Fact]
    public async Task WithTheRadioOffNothingIsAsked()
    {
        _query.IsOn = false;

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
        Assert.Equal(0, _query.Queries);
    }

    [Fact]
    public async Task AMissWithTheRadioLostMeanwhileIsNotOne()
    {
        _query.Reply = () =>
        {
            _query.IsOn = false;
            return new PhoneReply(BluetoothError.OtherError, 0, IsConnected: false);
        };

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
    }

    [Theory]
    [InlineData(true, PhoneProbe.Missed)]
    [InlineData(false, PhoneProbe.Inconclusive)]
    public async Task WithoutAnAnswerInTimeTheRadioDecides(bool isStillOn, PhoneProbe expected)
    {
        _query.Pending = new TaskCompletionSource<PhoneReply?>();
        var probe = ProbeAsync();
        Assert.False(probe.IsCompleted);
        _query.IsOn = isStillOn;

        _time.Advance(BluetoothPresence.QueryTimeout);

        Assert.Equal(expected, await probe.WaitAsync(Patience, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AQuestionThatWindowsKeepsIsNotAskedTwice()
    {
        var pending = _query.Pending = new TaskCompletionSource<PhoneReply?>();
        for (var i = 0; i < 3; i++)
        {
            // Still a phone that does not answer: the radio works.
            var probe = ProbeAsync();
            _time.Advance(BluetoothPresence.QueryTimeout);
            Assert.Equal(PhoneProbe.Missed, await probe.WaitAsync(Patience, TestContext.Current.CancellationToken));
        }

        Assert.Equal(
            PhoneProbe.Inconclusive,
            await _presence.ProbeAsync(new BluetoothAddress(1), TestContext.Current.CancellationToken));

        var late = ProbeAsync();
        pending.SetResult(new PhoneReply(BluetoothError.Success, 3, IsConnected: true));
        Assert.Equal(PhoneProbe.Answered, await late.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(1, _query.Queries);

        _query.Pending = null;
        Assert.Equal(PhoneProbe.Answered, await ProbeAsync());
        Assert.Equal(2, _query.Queries);
    }

    [Fact]
    public async Task AQuestionThatNeverEndsBlamesWindowsInTheEnd()
    {
        _query.Pending = new TaskCompletionSource<PhoneReply?>();
        var probe = ProbeAsync();
        _time.Advance(BluetoothPresence.MaxQueryAge);
        await probe.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
        Assert.Equal(1, _query.Queries);
    }

    [Fact]
    public async Task ARadioThatDoesNotAnswerIsNotAskedTwice()
    {
        _query.PendingRadio = new TaskCompletionSource<bool>();
        var probe = ProbeAsync();
        _time.Advance(BluetoothPresence.RadioTimeout);
        Assert.Equal(PhoneProbe.Inconclusive, await probe.WaitAsync(Patience, TestContext.Current.CancellationToken));

        Assert.Equal(PhoneProbe.Inconclusive, await ProbeAsync());
        Assert.Equal(1, _query.RadioReads);
        Assert.Equal(0, _query.Queries);
    }

    [Fact]
    public async Task QuittingEndsTheWait()
    {
        using var quit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _query.Pending = new TaskCompletionSource<PhoneReply?>();
        var probe = _presence.ProbeAsync(TestVectors.Address, quit.Token);

        await quit.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe.WaitAsync(Patience, CancellationToken.None));
    }

    [Fact]
    public async Task OnlyChangesAreLoggedAndNeverTheAddress()
    {
        await ProbeAsync();
        await ProbeAsync();
        _query.Reply = () => new PhoneReply(BluetoothError.DeviceNotConnected, 0, IsConnected: false);
        await ProbeAsync();
        await ProbeAsync();

        Assert.Equal(2, _log.Messages.Count);
        Assert.DoesNotContain(
            _log.Messages, message => message.Contains(TestVectors.Address.ToHex(), StringComparison.OrdinalIgnoreCase));
    }

    private Task<PhoneProbe> ProbeAsync() =>
        _presence.ProbeAsync(TestVectors.Address, TestContext.Current.CancellationToken);

    /// <summary>When pending, a call ignores its cancellation, as Windows may do.</summary>
    private sealed class FakeQuery : IPhoneQuery
    {
        public bool IsOn { get; set; } = true;

        public Func<PhoneReply?> Reply { get; set; } = () => new PhoneReply(BluetoothError.Success, 3, IsConnected: true);

        public TaskCompletionSource<PhoneReply?>? Pending { get; set; }

        public TaskCompletionSource<bool>? PendingRadio { get; set; }

        public int Queries { get; private set; }

        public int RadioReads { get; private set; }

        public Task<bool> IsRadioOnAsync(CancellationToken cancellationToken)
        {
            RadioReads++;
            return PendingRadio?.Task ?? Task.FromResult(IsOn);
        }

        public async Task<PhoneReply?> QueryAsync(BluetoothAddress address, CancellationToken cancellationToken)
        {
            Assert.Equal(TestVectors.Address, address);
            Queries++;
            return Pending is { } pending ? await pending.Task : Reply();
        }
    }
}
