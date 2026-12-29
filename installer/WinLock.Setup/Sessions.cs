using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace WinLock.Setup;

/// <summary>Users with a Windows session, as told by the session manager: needs no privilege.</summary>
internal static class Sessions
{
    public static IEnumerable<string> FindUsers()
    {
        if (!NativeMethods.WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var buffer, out var count))
        {
            return [];
        }

        try
        {
            var size = Marshal.SizeOf<NativeMethods.SessionInfo>();
            return [.. Enumerable.Range(0, count)
                .Select(index => Marshal.PtrToStructure<NativeMethods.SessionInfo>(buffer + (index * size)).SessionId)
                .Select(FindUser)
                .OfType<string>()];
        }
        finally
        {
            NativeMethods.WTSFreeMemory(buffer);
        }
    }

    public static string? FindUser(int session)
    {
        var name = Read(session, NativeMethods.WtsUserName);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        try
        {
            var account = new NTAccount(Read(session, NativeMethods.WtsDomainName), name);
            return account.Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }

    private static string? Read(int session, int information)
    {
        if (!NativeMethods.WTSQuerySessionInformation(IntPtr.Zero, session, information, out var buffer, out _))
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            NativeMethods.WTSFreeMemory(buffer);
        }
    }
}
