using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Guarding;

/// <summary>
/// Pipe between the application, which serves it, and its guardian. No other program may take either end:
/// the name is random, only one instance can exist, the access is reserved to the user at the same
/// integrity level, network clients are refused, and each end checks the process at the other end while
/// holding a handle to it, so that its identifier cannot be reused.
/// </summary>
internal static class GuardPipe
{
    public static string NewName() => $"WinLock.{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";

    public static unsafe NamedPipeServerStream CreateServer(string name)
    {
        const uint duplex = 0x00000003;
        const uint firstInstance = 0x00080000;
        const uint overlapped = 0x40000000;
        const uint rejectRemoteClients = 0x00000008;
        const uint bufferSize = 4096;

        nint descriptor = 0;
        try
        {
            Check(NativeMethods.ConvertStringSecurityDescriptorToSecurityDescriptor(SecurityDescriptor(), 1, out descriptor, 0));
            var attributes = new NativeMethods.SecurityAttributes
            {
                Length = (uint)sizeof(NativeMethods.SecurityAttributes),
                Descriptor = descriptor,
            };
            var handle = NativeMethods.CreateNamedPipe(
                $@"\\.\pipe\{name}",
                duplex | firstInstance | overlapped,
                rejectRemoteClients,
                1,
                bufferSize,
                bufferSize,
                0,
                in attributes);
            Check(!handle.IsInvalid);
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally
        {
            NativeMethods.LocalFree(descriptor);
        }
    }

    /// <summary>Waits for the expected process, and turns away any other one.</summary>
    /// <param name="server">Pipe, not connected.</param>
    /// <param name="expectedClient">Identifier of a process whose handle is held by the caller.</param>
    /// <param name="log">Diagnostic log.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    public static async Task AcceptAsync(
        NamedPipeServerStream server, int expectedClient, IEventLog log, CancellationToken cancellationToken)
    {
        while (true)
        {
            var client = 0;
            try
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                client = ClientOf(server);
                if (client == expectedClient)
                {
                    return;
                }
            }
            catch (IOException)
            {
                // The client left before it could be identified.
            }

            log.Write($"Guard channel: process {client} turned away.");
            server.Disconnect();
        }
    }

    /// <summary>Connects, or throws if the pipe is not served by the expected process.</summary>
    /// <param name="name">Name of the pipe.</param>
    /// <param name="expectedServer">Identifier of a process whose handle is held by the caller.</param>
    /// <param name="timeout">Longest wait for the pipe.</param>
    public static NamedPipeClientStream Connect(string name, int expectedServer, TimeSpan timeout)
    {
        // The other end must not be able to act on behalf of this process.
        var client = new NamedPipeClientStream(
            ".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
        try
        {
            client.Connect(timeout);
            Check(NativeMethods.GetNamedPipeServerProcessId(client.SafePipeHandle, out var server));
            return server == expectedServer
                ? client
                : throw new UnauthorizedAccessException($"The pipe is served by process {server}.");
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static int ClientOf(NamedPipeServerStream server) =>
        NativeMethods.GetNamedPipeClientProcessId(server.SafePipeHandle, out var client) ? (int)client : 0;

    private static string SecurityDescriptor()
    {
        using var identity = WindowsIdentity.GetCurrent();

        // The list says who: no network logon, then the user alone. The label excludes the processes of
        // this same user that are less privileged than this one, hence every ordinary program when the
        // application is elevated.
        return $"D:P(D;;GA;;;NU)(A;;GRGW;;;{identity.User})S:(ML;;NWNRNX;;;{IntegrityLevel(identity.AccessToken)})";
    }

    private static unsafe SecurityIdentifier IntegrityLevel(SafeAccessTokenHandle token)
    {
        const int tokenIntegrityLevel = 25;
        const uint capacity = 128;

        // TOKEN_MANDATORY_LABEL: pointer to the identifier, then its attributes; the identifier follows.
        var label = stackalloc nint[(int)capacity / sizeof(nint)];
        Check(NativeMethods.GetTokenInformation(token, tokenIntegrityLevel, label, capacity, out _));
        return new SecurityIdentifier(label[0]);
    }

    private static void Check(bool succeeded)
    {
        if (!succeeded)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }
}
