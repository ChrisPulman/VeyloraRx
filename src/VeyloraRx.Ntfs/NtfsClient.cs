// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ntfs;

/// <summary>Validates the local index service before sending any drive request.</summary>
public static partial class NtfsClient
{
    /// <summary>Shared service lookup for both endpoints. Each invocation samples the current process.</summary>
    private static readonly Func<uint> Lookup = NtfsService.ProcessId;

    /// <summary>Gets the local identification-only rendezvous endpoint.</summary>
    public static Guid Rendezvous { get; } = new("fe9124e3-f3c6-4b17-bd2f-f4ac54fd5bf5");

    /// <summary>Gets the discovery endpoint for complete packed generations.</summary>
    public static Guid PageEndpoint { get; } = new("4d52f672-ba82-415f-bc29-a3d28f57e1a1");

    /// <summary>Requests an authorized drive generation from the installed service.</summary>
    /// <param name="drive">Uppercase drive letter.</param>
    /// <param name="budget">Client byte limit.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Complete response or null for an absent service or declined request.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<NtfsImage?> FetchAsync(char drive, int budget, CancellationToken token) =>
        FetchAsync(PageEndpoint, drive, budget, 0, Lookup, token);

    /// <summary>Requests a verified service operation from a background worker.</summary>
    /// <param name="drive">Uppercase local drive letter.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>False if the service is absent or verification was declined. Transport failures require scanner fallback.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<bool> VerifyAsync(char drive, CancellationToken token) =>
        VerifyAsync(Rendezvous, drive, 0, Lookup, token);

    /// <summary>Checks the live pipe owner against an independently established Windows process and session.</summary>
    /// <param name="pipe">Connected client handle.</param>
    /// <param name="process">Expected process identifier.</param>
    /// <param name="session">Expected Windows session.</param>
    /// <returns>True only for an exact match.</returns>
    public static bool IsServer(SafePipeHandle pipe, uint process, uint session) =>
        NativeMethods.GetNamedPipeServerProcessId(pipe, out var owner) != 0 && owner == process
        && NativeMethods.GetNamedPipeServerSessionId(pipe, out var actual) != 0 && actual == session;

    /// <summary>Reads an authorized generation over the same verified connection.</summary>
    /// <param name="endpoint">Discovery identifier.</param>
    /// <param name="drive">Drive letter.</param>
    /// <param name="budget">Remaining byte allowance.</param>
    /// <param name="session">Server session.</param>
    /// <param name="lookup">Process authority.</param>
    /// <param name="token">Operation lifetime.</param>
    /// <returns>Complete generation or null.</returns>
    internal static async Task<NtfsImage?> FetchAsync(Guid endpoint, char drive, int budget, uint session, Func<uint> lookup, CancellationToken token)
    {
        NtfsImage? image = null;
        _ = await VerifyAsync(endpoint, drive, session, lookup, token, ReceiveAsync).ConfigureAwait(false);
        return image;

        async Task ReceiveAsync(Stream pipe, CancellationToken lifetime) =>
            image = await NtfsImage.ReadAsync(pipe, budget, lifetime).ConfigureAwait(false);
    }

    /// <summary>Performs discovery with identification rights, then uses the server's already listening private instance.</summary>
    /// <param name="endpoint">Rendezvous identifier.</param>
    /// <param name="drive">Local drive letter.</param>
    /// <param name="session">Service session.</param>
    /// <param name="lookup">Independent process authority.</param>
    /// <param name="token">Request lifetime.</param>
    /// <param name="receive">Optional response reader for the page endpoint.</param>
    /// <returns>Verification result.</returns>
    /// <exception cref="UnauthorizedAccessException">Endpoint ownership changed or could not be verified.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid drive letter.</exception>
    internal static async Task<bool> VerifyAsync(Guid endpoint, char drive, uint session, Func<uint> lookup, CancellationToken token, Func<Stream, CancellationToken, Task>? receive = null)
    {
        const int GuidSize = 16;
        const uint Synchronize = 0x00100000;
        token.ThrowIfCancellationRequested();
        if (!char.IsAsciiLetterUpper(drive))
        {
            throw new ArgumentOutOfRangeException(nameof(drive));
        }

        var process = lookup();
        if (process == 0)
        {
            return false;
        }

        using var owner = NativeMethods.OpenProcess(Synchronize, 0, process);
        if (owner.IsInvalid)
        {
            return false;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(NtfsSession.TransportSeconds));
        await using var discovery = Connect(endpoint, TokenImpersonationLevel.Identification);
        await discovery.ConnectAsync(deadline.Token).ConfigureAwait(false);
        Authenticate(discovery, process, session, lookup, owner);
        var buffer = new byte[GuidSize];
        await discovery.ReadExactlyAsync(buffer, deadline.Token).ConfigureAwait(false);
        Authenticate(discovery, process, session, lookup, owner);
        await using var request = Connect(new(buffer), TokenImpersonationLevel.Impersonation);
        await request.ConnectAsync(deadline.Token).ConfigureAwait(false);
        Authenticate(request, process, session, lookup, owner);
        "VRX1"u8.CopyTo(buffer);
        const int DriveIndex = 4;
        buffer[DriveIndex] = (byte)drive;
        await request.WriteAsync(buffer.AsMemory(0, DriveIndex + 1), deadline.Token).ConfigureAwait(false);
        if (receive is not null)
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(NtfsSession.InventorySeconds));
        }

        await request.ReadExactlyAsync(buffer.AsMemory(0, 1), deadline.Token).ConfigureAwait(false);
        if (buffer[0] != 1)
        {
            return false;
        }

        if (receive is not null)
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(NtfsSession.TransportSeconds));
            await receive(request, deadline.Token).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Requires the same running service before either pipe is used.</summary>
    /// <param name="pipe">Connected client.</param>
    /// <param name="process">Expected service process.</param>
    /// <param name="session">Expected session.</param>
    /// <param name="lookup">Process authority.</param>
    /// <param name="owner">Pinned service process.</param>
    /// <exception cref="UnauthorizedAccessException">The service is no longer trusted.</exception>
    internal static void Authenticate(NamedPipeClientStream pipe, uint process, uint session, Func<uint> lookup, SafeProcessHandle owner)
    {
        const uint WaitTimeout = 258;
        if (!IsServer(pipe.SafePipeHandle, process, session) || lookup() != process || NativeMethods.WaitForSingleObject(owner, 0) != WaitTimeout)
        {
            throw new UnauthorizedAccessException("The NTFS service owner could not be verified.");
        }
    }

    /// <summary>Constructs a non-inheritable client restricted to the local machine.</summary>
    /// <param name="endpoint">Endpoint identifier.</param>
    /// <param name="level">Security quality of service.</param>
    /// <returns>Disconnected local client.</returns>
    private static NamedPipeClientStream Connect(Guid endpoint, TokenImpersonationLevel level) =>
        new(".", NtfsSession.Name(endpoint), NtfsSession.ClientRights, PipeOptions.Asynchronous, level, HandleInheritability.None);

    /// <summary>Native identity checks.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Queries server PID.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial int GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint process);

        /// <summary>Queries server session.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial int GetNamedPipeServerSessionId(SafePipeHandle pipe, out uint session);

        /// <summary>Opens the expected process for liveness checks.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial SafeProcessHandle OpenProcess(uint access, int inherit, uint process);

        /// <summary>Polls for termination.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
    }
}
