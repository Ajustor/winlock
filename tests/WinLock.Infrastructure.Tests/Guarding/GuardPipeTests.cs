using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using WinLock.Infrastructure.Guarding;
using Xunit;

namespace WinLock.Infrastructure.Tests.Guarding;

/// <summary>Real pipes with random names, inside this process.</summary>
public sealed class GuardPipeTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string _name = GuardPipe.NewName();
    private readonly MemoryLog _log = new();
    private readonly NamedPipeServerStream _server;

    public GuardPipeTests() => _server = GuardPipe.CreateServer(_name);

    public void Dispose() => _server.Dispose();

    [Fact]
    public void NamesCannotBeGuessed()
    {
        Assert.NotEqual(_name, GuardPipe.NewName());
        Assert.Equal("WinLock.".Length + 32, _name.Length);
    }

    [Fact]
    public async Task TheExpectedProcessIsAcceptedAndHeardBothWays()
    {
        var accepting = GuardPipe.AcceptAsync(_server, Environment.ProcessId, _log, TestContext.Current.CancellationToken);
        await using var client = GuardPipe.Connect(_name, Environment.ProcessId, Patience);
        await accepting.WaitAsync(Patience, TestContext.Current.CancellationToken);

        using var received = new AutoResetEvent(false);
        using var here = new GuardChannel(_server, () => received.Set(), _log);
        using var there = new GuardChannel(client, () => received.Set(), _log);
        here.Send(new GuardMessage(7, true));
        Assert.Equal(new GuardMessage(7, true), Receive(there, received));
        there.Send(new GuardMessage(8, false));
        Assert.Equal(new GuardMessage(8, false), Receive(here, received));

        there.Dispose();
        Assert.True(SpinWait.SpinUntil(() => here.IsClosed, Patience));
    }

    [Fact]
    public async Task AnotherProcessIsTurnedAwayAndTheGuardianCanStillConnect()
    {
        // No other process can be used as an impostor here: this one is not the expected one.
        using var guardian = new HarmlessProcess();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var accepting = GuardPipe.AcceptAsync(_server, guardian.Id, _log, stop.Token);

        for (var i = 0; i < 2; i++)
        {
            await using var impostor = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await impostor.ConnectAsync(Patience, TestContext.Current.CancellationToken);

            // Disconnected by the server, without a word.
            await Assert.ThrowsAnyAsync<Exception>(
                async () => await impostor.ReadExactlyAsync(new byte[1], TestContext.Current.CancellationToken)
                    .AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken));
        }

        Assert.False(accepting.IsCompleted);
        Assert.Contains(_log.Messages, message => message.Contains($"process {Environment.ProcessId} turned away", StringComparison.Ordinal));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => accepting);
    }

    [Fact]
    public void AGuardianRefusesAPipeServedByAnotherProcess()
    {
        using var app = new HarmlessProcess();

        Assert.Throws<UnauthorizedAccessException>(() => GuardPipe.Connect(_name, app.Id, Patience));
    }

    [Fact]
    public void TheNameCannotBeServedTwice()
    {
        Assert.Throws<Win32Exception>(() => GuardPipe.CreateServer(_name));
        Assert.ThrowsAny<Exception>(() =>
        {
            using var second = new NamedPipeServerStream(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances);
        });
    }

    [Fact]
    public void OnlyTheUserAtTheSameIntegrityLevelHasAccess()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var descriptor = ReadDescriptor();

        // Refused to the network, granted to the user, and nobody else.
        var access = descriptor.DiscretionaryAcl!.Cast<CommonAce>().ToList();
        Assert.Equal(2, access.Count);
        Assert.Equal((AceQualifier.AccessDenied, new SecurityIdentifier(WellKnownSidType.NetworkSid, null)), (access[0].AceQualifier, access[0].SecurityIdentifier));
        Assert.Equal((AceQualifier.AccessAllowed, identity.User), (access[1].AceQualifier, access[1].SecurityIdentifier));

        // SYSTEM_MANDATORY_LABEL_ACE: neither read, write nor execute from a lower level.
        const byte mandatoryLabel = 0x11;
        var label = Assert.IsType<CustomAce>(Assert.Single(descriptor.SystemAcl!.Cast<GenericAce>()));
        Assert.Equal(mandatoryLabel, (byte)label.AceType);
        var opaque = label.GetOpaque()!;
        Assert.Equal(7, BitConverter.ToInt32(opaque, 0));
        var level = new SecurityIdentifier(opaque, sizeof(int)).Value;
        Assert.StartsWith("S-1-16-", level, StringComparison.Ordinal);

        // As much as this process: medium for ordinary tests, high for the elevated application.
        var isElevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        Assert.InRange(int.Parse(level["S-1-16-".Length..], null), isElevated ? 0x3000 : 0x1000, 0x4000);
    }

    private static GuardMessage Receive(GuardChannel channel, WaitHandle received)
    {
        GuardMessage message = default;
        Assert.True(SpinWait.SpinUntil(() => channel.TryReceive(out message), Patience));
        return message;
    }

    private RawSecurityDescriptor ReadDescriptor()
    {
        const int accessAndLabel = 0x04 | 0x10;
        var bytes = new byte[1024];
        Assert.True(GetKernelObjectSecurity(_server.SafePipeHandle.DangerousGetHandle(), accessAndLabel, bytes, bytes.Length, out _));
        return new RawSecurityDescriptor(bytes, 0);
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetKernelObjectSecurity(nint handle, int information, byte[] descriptor, int length, out int needed);
}
