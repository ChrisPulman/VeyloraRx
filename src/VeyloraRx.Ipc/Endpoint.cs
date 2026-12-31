// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ipc;

/// <summary>Names the endpoint for the current Windows logon and session.</summary>
public static partial class Endpoint
{
    /// <summary>Gets the current logon endpoint.</summary>
    public static string ForCurrentSession
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = RequireUser(identity.User);
            return $"VeyloraRx.v1.{user.Value}.{GetLogonId(identity.AccessToken)}.{ProcessSessionId}";
        }
    }

    /// <summary>Gets the session of this process without retaining a process handle.</summary>
    internal static int ProcessSessionId { get; } = ReadSession();

    /// <summary>Reads the authentication identifier from Windows token statistics.</summary>
    /// <param name="token">The current Windows access token.</param>
    /// <returns>The logon authentication identifier.</returns>
    /// <exception cref="Win32Exception">Windows refused the token query.</exception>
    internal static unsafe long GetLogonId(SafeAccessTokenHandle token)
    {
        const int TokenStatistics = 10;
        const int StatisticsSize = 64;
        const int AuthenticationIdOffset = 8;
        Span<byte> statistics = stackalloc byte[StatisticsSize];
        fixed (byte* pointer = statistics)
        {
            if (!GetTokenInformation(token, TokenStatistics, pointer, StatisticsSize, out _))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        return BinaryPrimitives.ReadInt64LittleEndian(statistics[AuthenticationIdOffset..]);
    }

    /// <summary>Requires a real Windows user before creating a user-scoped endpoint or ACL.</summary>
    /// <param name="user">The token user.</param>
    /// <returns>The required user SID.</returns>
    /// <exception cref="InvalidOperationException">The identity has no user SID.</exception>
    internal static SecurityIdentifier RequireUser(SecurityIdentifier? user) =>
        user ?? throw new InvalidOperationException("A Windows logon identity is required.");

    /// <summary>Reads the fixed process session once, independently of the caller's token.</summary>
    /// <returns>The Windows session hosting this process.</returns>
    private static int ReadSession()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }

    /// <summary>Reads token information from the trusted system library.</summary>
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, byte* information, int length, out int returnedLength);
}
