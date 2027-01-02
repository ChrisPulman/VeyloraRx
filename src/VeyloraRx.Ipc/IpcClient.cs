// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ipc;

/// <summary>Connects only to the current local Windows logon.</summary>
public static partial class IpcClient
{
    /// <summary>Transport deadline in seconds.</summary>
    private const int TransportTimeoutSeconds = 5;

    /// <summary>Sends one request without retrying actions.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="ArgumentNullException">The operation failed with ArgumentNullException.</exception>
    /// <exception cref="InvalidOperationException">The operation failed with InvalidOperationException.</exception>
    /// <exception cref="InvalidDataException">The operation failed with InvalidDataException.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<IpcResponse> SendAsync(IpcRequest request, CancellationToken cancellationToken) =>
        SendAsync(request, null, Endpoint.ProcessSessionId, cancellationToken);

    /// <summary>Sends to a test-owned local endpoint with an explicit expected server session.</summary>
    /// <param name="request">The request.</param>
    /// <param name="isolatedEndpoint">The isolated test endpoint, or the current logon endpoint.</param>
    /// <param name="expectedSession">The required server session.</param>
    /// <param name="cancellationToken">The caller cancellation.</param>
    /// <returns>The correlated response.</returns>
    /// <exception cref="UnauthorizedAccessException">The server session cannot be trusted.</exception>
    internal static async ValueTask<IpcResponse> SendAsync(IpcRequest request, string? isolatedEndpoint, int expectedSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(TransportTimeoutSeconds));
        await using var pipe = new NamedPipeClientStream(
            ".",
            IpcServer.ResolveEndpoint(isolatedEndpoint),
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(deadline.Token).ConfigureAwait(false);
        if (!IsServerInSession(pipe.SafePipeHandle, expectedSession))
        {
            throw new UnauthorizedAccessException("The pipe server does not belong to the current Windows session.");
        }

        var header = new byte[sizeof(int)];
        await IpcProtocol.WriteFrameAsync(pipe, header, IpcJson.SerializeRequest(request), deadline.Token).ConfigureAwait(false);
        var response = await IpcProtocol.ReadFrameAsync(pipe, header, IpcJson.ParseResponse, deadline.Token).ConfigureAwait(false);
        return ValidateResponse(response, request.RequestId);
    }

    /// <summary>Checks the actual connected server, failing closed when Windows cannot identify it.</summary>
    /// <param name="pipe">The connected pipe handle.</param>
    /// <param name="expectedSession">The required Windows session.</param>
    /// <returns>Whether the server belongs to the expected session.</returns>
    internal static bool IsServerInSession(SafePipeHandle pipe, int expectedSession) =>
        GetNamedPipeServerSessionId(pipe, out var session) && session == expectedSession;

    /// <summary>Checks response presence and request correlation.</summary>
    /// <param name="response">The decoded response.</param>
    /// <param name="requestId">Expected request identifier.</param>
    /// <returns>The correlated response.</returns>
    /// <exception cref="InvalidDataException">The response is missing or belongs to a different request.</exception>
    internal static IpcResponse ValidateResponse(IpcResponse? response, string requestId)
    {
        if (response is null)
        {
            throw new InvalidDataException("Missing response.");
        }

        if (response.RequestId != requestId)
        {
            throw new InvalidDataException("Response correlation mismatch.");
        }

        if (!IsConsistent(response))
        {
            throw new InvalidDataException("Invalid response status or error.");
        }

        return response;
    }

    /// <summary>Requires failure details exactly when the shell reports an error.</summary>
    /// <param name="response">The correlated reply.</param>
    /// <returns>Whether the client can safely interpret the outcome.</returns>
    private static bool IsConsistent(IpcResponse response) =>
        response.Status switch
        {
            "ok" or "pending" or "handed_off" => response.Error is null,
            "error" => response.Error is { } error && !string.IsNullOrWhiteSpace(error.Code) && !string.IsNullOrWhiteSpace(error.Message),
            _ => false,
        };

    /// <summary>Reads the connected server session from the trusted system library.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerSessionId(SafePipeHandle pipe, out int serverSessionId);
}
