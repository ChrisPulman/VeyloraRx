// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ntfs;

/// <summary>Accepts one local NTFS request and confines synchronous verification to its Windows identity.</summary>
public static partial class NtfsSession
{
    /// <summary>Bounds local handshakes and completed page transfers independently.</summary>
    internal const int TransportSeconds = 5;

    /// <summary>Bounds authenticated page construction, including a possible journal replay.</summary>
    internal const int InventorySeconds = 60;

    /// <summary>Length of the private drive request.</summary>
    private const int RequestSize = 5;

    /// <summary>Gets the endpoint rights for a local requesting process.</summary>
    public static PipeAccessRights ClientRights => PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadAttributes;

    /// <summary>Resolves the server-assigned endpoint.</summary>
    /// <param name="endpoint">Server-assigned identifier.</param>
    /// <returns>Local pipe name.</returns>
    public static string Name(Guid endpoint) => $"VeyloraRx.Index.{endpoint:N}";

    /// <summary>Reads a versioned drive request before assuming the caller's security context.</summary>
    /// <param name="endpoint">Server-assigned identifier for this listener.</param>
    /// <param name="verify">Synchronous server verifier. Select a trusted local NTFS volume and stage authorized results only.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Whether verification succeeded. Publish only after the operation returns successfully.</returns>
    /// <exception cref="InvalidDataException">The request was malformed.</exception>
    public static async Task<bool> ServeAsync(Guid endpoint, Func<SecurityIdentifier, char, CancellationToken, bool> verify, CancellationToken token)
    {
        await using var pipe = Listen(endpoint);
        await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
        return await ReceiveAsync(pipe, verify, token).ConfigureAwait(false);
    }

    /// <summary>Stages one generation under impersonation and sends it only after reversion.</summary>
    /// <param name="endpoint">Page discovery endpoint.</param>
    /// <param name="build">Synchronous per-user generation builder. Return null to decline.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Whether a complete generation was sent.</returns>
    public static Task<bool> OfferPagesAsync(Guid endpoint, Func<SecurityIdentifier, char, CancellationToken, NtfsImage?> build, CancellationToken token)
    {
        NtfsImage? image = null;
        return OfferAsync(endpoint, Stage, SendAsync, token);

        bool Stage(SecurityIdentifier user, char drive, CancellationToken lifetime)
        {
            image = build(user, drive, lifetime);
            return image is not null;
        }

        Task SendAsync(Stream pipe, CancellationToken lifetime) => image!.WriteAsync(pipe, lifetime);
    }

    /// <summary>Offers an already listening private pipe over an identification-only rendezvous.</summary>
    /// <param name="endpoint">Server rendezvous.</param>
    /// <param name="verify">Synchronous authorized verifier.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Result sent after identity reversion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<bool> OfferAsync(Guid endpoint, Func<SecurityIdentifier, char, CancellationToken, bool> verify, CancellationToken token) =>
        OfferAsync(endpoint, verify, null, token);

    /// <summary>Offers an already listening private pipe over an identification-only rendezvous.</summary>
    /// <param name="endpoint">Server rendezvous.</param>
    /// <param name="verify">Synchronous authorized verifier.</param>
    /// <param name="send">Optional transfer after successful verification.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Result sent after identity reversion.</returns>
    internal static async Task<bool> OfferAsync(Guid endpoint, Func<SecurityIdentifier, char, CancellationToken, bool> verify, Func<Stream, CancellationToken, Task>? send, CancellationToken token)
    {
        await using var discovery = Listen(endpoint);
        await discovery.WaitForConnectionAsync(token).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(TransportSeconds));
        var process = ClientProcess(discovery.SafePipeHandle);
        var id = Guid.NewGuid();
        await using var request = Listen(id);
        var buffer = id.ToByteArray();
        await discovery.WriteAsync(buffer, timeout.Token).ConfigureAwait(false);
        return await ExchangeAsync(discovery, request, process, buffer, verify, send, timeout).ConfigureAwait(false);
    }

    /// <summary>Reads the client process recorded by Windows on the local connection.</summary>
    /// <param name="pipe">Server end of the connection.</param>
    /// <returns>Process identifier or zero on failure.</returns>
    internal static uint ClientProcess(SafePipeHandle pipe) =>
        GetNamedPipeClientProcessId(pipe, out var process) != 0 ? process : 0;

    /// <summary>Rejects private requests from a different process before reading or impersonating.</summary>
    /// <param name="pipe">Private pipe.</param>
    /// <param name="process">Process that opened the discovery connection.</param>
    /// <exception cref="UnauthorizedAccessException">Client continuity could not be established.</exception>
    internal static void RequireSameClient(SafePipeHandle pipe, uint process)
    {
        if (process == 0 || ClientProcess(pipe) != process)
        {
            throw new UnauthorizedAccessException("The index client changed during the handoff.");
        }
    }

    /// <summary>Reads the complete request immediately before impersonating its sender.</summary>
    /// <param name="pipe">Single-use connection.</param>
    /// <param name="verify">Authorized verifier.</param>
    /// <param name="token">Operation lifetime.</param>
    /// <returns>Verification result.</returns>
    /// <exception cref="InvalidDataException">The request was malformed.</exception>
    internal static async Task<bool> ReceiveAsync(NamedPipeServerStream pipe, Func<SecurityIdentifier, char, CancellationToken, bool> verify, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(TransportSeconds));
        var drive = await ReadDriveAsync(pipe, new byte[RequestSize], deadline.Token).ConfigureAwait(false);
        return Dispatch(pipe, drive, verify, token);
    }

    /// <summary>Creates a single-instance endpoint for interactive local clients.</summary>
    /// <param name="endpoint">Server-assigned identifier.</param>
    /// <returns>Owned listening pipe.</returns>
    internal static NamedPipeServerStream Listen(Guid endpoint)
    {
        const int BufferSize = 4096;
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), ClientRights, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            Name(endpoint),
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            BufferSize,
            BufferSize,
            security);
    }

    /// <summary>Validates the caller token without accepting any identity from the wire.</summary>
    /// <param name="client">Current impersonated thread identity.</param>
    /// <returns>Authenticated client SID.</returns>
    /// <exception cref="UnauthorizedAccessException">No suitable caller token is present.</exception>
    internal static SecurityIdentifier RequireClient(WindowsIdentity? client)
    {
        if (client is not { ImpersonationLevel: TokenImpersonationLevel.Impersonation, IsAuthenticated: true, User: { } user })
        {
            throw new UnauthorizedAccessException("Local client impersonation is required.");
        }

        return user;
    }

    /// <summary>Propagates verification errors only after the pipe has reverted the thread identity.</summary>
    /// <param name="pipe">Connected pipe with a complete request already read.</param>
    /// <param name="drive">Requested drive.</param>
    /// <param name="verify">Synchronous verification boundary.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Verification outcome after reversion.</returns>
    internal static bool Dispatch(NamedPipeServerStream pipe, char drive, Func<SecurityIdentifier, char, CancellationToken, bool> verify, CancellationToken token)
    {
        ExceptionDispatchInfo? failure = null;
        var verified = false;
        pipe.RunAsClient(() =>
        {
            try
            {
                using var client = WindowsIdentity.GetCurrent(true);
                var user = RequireClient(client);
                token.ThrowIfCancellationRequested();
                verified = verify(user, drive, token);
            }
            catch (Exception error)
            {
                // Let RunAsClient check its reversion result even when the verifier failed.
                failure = ExceptionDispatchInfo.Capture(error);
            }
        });
        failure?.Throw();
        token.ThrowIfCancellationRequested();
        return verified;
    }

    /// <summary>Keeps both ends alive until the final monitor callback completes.</summary>
    /// <param name="discovery">Connected identification pipe.</param>
    /// <param name="request">Listening private pipe.</param>
    /// <param name="process">Discovery client process.</param>
    /// <param name="buffer">Reusable endpoint buffer.</param>
    /// <param name="verify">Impersonated operation.</param>
    /// <param name="send">Optional image transfer after reversion.</param>
    /// <param name="timeout">Session cancellation source owned by the caller.</param>
    /// <returns>Whether the client was accepted.</returns>
    private static async Task<bool> ExchangeAsync(
        NamedPipeServerStream discovery,
        NamedPipeServerStream request,
        uint process,
        byte[] buffer,
        Func<SecurityIdentifier, char, CancellationToken, bool> verify,
        Func<Stream, CancellationToken, Task>? send,
        CancellationTokenSource timeout)
    {
        // Only discovery is monitored. The private pipe's last read establishes the impersonation token.
        using var stop = new CancellationTokenSource();
        var monitor = MonitorAsync(discovery, buffer.AsMemory(buffer.Length - 1), timeout, stop.Token);
        try
        {
            await request.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            RequireSameClient(request.SafePipeHandle, process);
            var drive = await ReadDriveAsync(request, buffer.AsMemory(0, RequestSize), timeout.Token).ConfigureAwait(false);
            if (send is not null)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(InventorySeconds));
            }

            var accepted = Dispatch(request, drive, verify, timeout.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(TransportSeconds));
            buffer[0] = Convert.ToByte(accepted);
            await request.WriteAsync(buffer.AsMemory(0, 1), timeout.Token).ConfigureAwait(false);
            if (accepted && send is not null)
            {
                await send(request, timeout.Token).ConfigureAwait(false);
            }

            return accepted;
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await monitor.ConfigureAwait(false);
        }
    }

    /// <summary>Reads the sole request before invoking the impersonated operation.</summary>
    /// <param name="pipe">Connected private pipe.</param>
    /// <param name="request">Five bytes of exclusively owned scratch space.</param>
    /// <param name="token">Handshake deadline.</param>
    /// <returns>Validated drive letter.</returns>
    /// <exception cref="InvalidDataException">The request was malformed.</exception>
    private static async ValueTask<char> ReadDriveAsync(NamedPipeServerStream pipe, Memory<byte> request, CancellationToken token)
    {
        await pipe.ReadExactlyAsync(request, token).ConfigureAwait(false);
        var drive = (char)request.Span[^1];
        if (!request.Span[..^1].SequenceEqual("VRX1"u8) || !char.IsAsciiLetterUpper(drive))
        {
            throw new InvalidDataException("Invalid NTFS request.");
        }

        return drive;
    }

    /// <summary>Cancels abandoned work without polling or reading another message under impersonation.</summary>
    /// <param name="pipe">Identification-only rendezvous held through the response.</param>
    /// <param name="scratch">Reserved byte outside the request and acknowledgement.</param>
    /// <param name="lifetime">Work to cancel if the peer leaves.</param>
    /// <param name="stop">Normal end of the exchange.</param>
    /// <returns>Completion of the outstanding read and cancellation callbacks.</returns>
    /// <exception cref="InvalidDataException">The client sent unexpected discovery traffic.</exception>
    private static async Task MonitorAsync(NamedPipeServerStream pipe, Memory<byte> scratch, CancellationTokenSource lifetime, CancellationToken stop)
    {
        try
        {
            if (await pipe.ReadAsync(scratch, stop).ConfigureAwait(false) != 0)
            {
                throw new InvalidDataException("Unexpected NTFS discovery traffic.");
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            if (!stop.IsCancellationRequested)
            {
                await lifetime.CancelAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Retrieves the local pipe client identifier.</summary>
    /// <param name="pipe">Server pipe handle.</param>
    /// <param name="process">Client process.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint process);
}
