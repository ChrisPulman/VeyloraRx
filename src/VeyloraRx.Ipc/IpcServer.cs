// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ipc;

/// <summary>Hosts bounded current-user IPC. The callback must marshal UI work and observe cancellation.</summary>
[DebuggerDisplay("Local logon IPC server")]
public sealed partial class IpcServer
{
    /// <summary>Maximum simultaneous connections.</summary>
    internal const int ClientLimit = 8;

    /// <summary>Unsuccessful command reply.</summary>
    private const string ErrorStatus = "error";

    /// <summary>Pipe buffer size.</summary>
    private const int BufferSize = 4_096;

    /// <summary>Maximum identifier length guaranteed to fit in a failure reply.</summary>
    private const int MaximumRequestId = 128;

    /// <summary>Transport timeout.</summary>
    private const int TransportTimeoutSeconds = 5;

    /// <summary>Bounds callbacks even when a host does not honor cancellation promptly.</summary>
    private static readonly SemaphoreSlim CallbackSlots = new(ClientLimit, ClientLimit);

    /// <summary>Serializes failed lane replacement so other instances retain endpoint ownership.</summary>
    private readonly Lock _repair = new();

    /// <summary>Handles shutdown only after the client receives its response.</summary>
    private readonly Action<IpcResponse>? _delivered;

    /// <summary>Command callback.</summary>
    private readonly Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> _handler;

    /// <summary>Native client identity policy.</summary>
    private readonly Func<SafePipeHandle, bool> _isClientInSession;

    /// <summary>Initializes a new instance of the <see cref="IpcServer"/> class.</summary>
    /// <param name="handler">The validated command handler.</param>
    public IpcServer(Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> handler)
        : this(handler, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcServer"/> class.</summary>
    /// <param name="handler">The validated request handler.</param>
    /// <param name="delivered">Optional callback after the client closes its end of the pipe.</param>
    public IpcServer(Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> handler, Action<IpcResponse>? delivered)
        : this(handler, delivered, IsClientInCurrentSession)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IpcServer"/> class.</summary>
    /// <param name="handler">The request handler.</param>
    /// <param name="delivered">The delivery observer.</param>
    /// <param name="isClientInSession">The native identity policy.</param>
    internal IpcServer(
        Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> handler,
        Action<IpcResponse>? delivered,
        Func<SafePipeHandle, bool> isClientInSession)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
        _delivered = delivered;
        _isClientInSession = isClientInSession;
    }

    /// <summary>Gets a local, test-owned endpoint override; production uses the current logon endpoint.</summary>
    internal string? IsolatedEndpoint { get; init; }

    /// <summary>Gets the native reset operation for an accepted connection.</summary>
    internal Action<NamedPipeServerStream> Disconnect { get; init; } = static pipe => pipe.Disconnect();

    /// <summary>Gets the protected pipe factory for initial and replacement instances.</summary>
    internal Func<string, PipeSecurity, bool, NamedPipeServerStream> OpenPipe { get; init; } = CreatePipe;

    /// <summary>Runs eight bounded client lanes until cancellation. A second host fails closed.</summary>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="ArgumentNullException">The operation failed with ArgumentNullException.</exception>
    /// <exception cref="InvalidOperationException">The operation failed with InvalidOperationException.</exception>
    /// <exception cref="InvalidDataException">The operation failed with InvalidDataException.</exception>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var name = ResolveEndpoint(IsolatedEndpoint);
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        using var identity = WindowsIdentity.GetCurrent();
        var user = Endpoint.RequireUser(identity.User);
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pipes = new NamedPipeServerStream[ClientLimit];
        try
        {
            for (var i = 0; i < pipes.Length; i++)
            {
                pipes[i] = OpenPipe(name, security, i == 0);
            }

            var lanes = new Task[ClientLimit];
            for (var i = 0; i < lanes.Length; i++)
            {
                lanes[i] = ServeAsync(pipes, i, name, security, lifetime.Token);
            }

            _ = await Task.WhenAny(lanes).ConfigureAwait(false);
            await lifetime.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(lanes).ConfigureAwait(false);
        }
        finally
        {
            DisposePipes(pipes);
        }
    }

    /// <summary>Checks the expected Windows session against the actual connected client.</summary>
    /// <param name="pipe">The connected pipe.</param>
    /// <param name="expectedSession">The host session.</param>
    /// <returns>Whether Windows identified a client in the expected session.</returns>
    internal static bool IsClientInSession(SafePipeHandle pipe, int expectedSession) =>
        GetNamedPipeClientSessionId(pipe, out var session) && session == expectedSession;

    /// <summary>Resolves a local endpoint without opening any pipe.</summary>
    /// <param name="isolatedEndpoint">The optional test-owned endpoint.</param>
    /// <returns>The validated test endpoint or current logon endpoint.</returns>
    internal static string ResolveEndpoint(string? isolatedEndpoint) =>
        ValidateIsolatedEndpoint(isolatedEndpoint) ?? Endpoint.ForCurrentSession;

    /// <summary>Rejects remote paths and names outside the isolated test namespace.</summary>
    /// <param name="name">The optional isolated name.</param>
    /// <returns>The validated name.</returns>
    /// <exception cref="ArgumentException">The endpoint is not an isolated local pipe name.</exception>
    internal static string? ValidateIsolatedEndpoint(string? name)
    {
        const int MaximumNameLength = 200;
        if (name is not null && (!name.StartsWith("VeyloraRx.Tests.", StringComparison.Ordinal) || name.Length > MaximumNameLength || name.AsSpan().IndexOfAny("\\/:\0") >= 0))
        {
            throw new ArgumentException("An isolated local test endpoint is required.", nameof(name));
        }

        return name;
    }

    /// <summary>Creates a protected pipe instance.</summary>
    /// <param name="name">The name.</param>
    /// <param name="security">The security.</param>
    /// <param name="first">The first.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static NamedPipeServerStream CreatePipe(string name, PipeSecurity security, bool first) =>
        NamedPipeServerStreamAcl.Create(
            name,
            PipeDirection.InOut,
            ClientLimit,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None),
            BufferSize,
            BufferSize,
            security);

    /// <summary>Reports an uncertain outcome without disclosing exception details or retrying the action.</summary>
    /// <param name="request">Command that started execution.</param>
    /// <param name="exception">Failure from the command callback.</param>
    /// <returns>A correlated failure.</returns>
    internal static IpcResponse HandlerFailure(IpcRequest request, Exception exception)
    {
        Trace.TraceWarning("Command handler failed ({0}).", exception.HResult);
        return new(request.RequestId, ErrorStatus, Error: new("handler_failed", "The command outcome could not be confirmed. Check its state before retrying."));
    }

    /// <summary>Processes one bounded request.</summary>
    /// <param name="header">Length scratch space owned exclusively by the serving lane.</param>
    /// <param name="pipe">The pipe.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    internal async Task ProcessRequestAsync(byte[] header, Stream pipe, CancellationToken cancellationToken)
    {
        IpcRequest? request;
        try
        {
            request = await IpcProtocol.ReadFrameAsync(pipe, header, IpcJson.ParseRequest, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            // The frame has no trustworthy request identifier. Close only this connection.
            return;
        }

        var id = request?.RequestId ?? string.Empty;
        var response = IsValid(request)
            ? await DispatchAsync(request!, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false)
            : new IpcResponse(id, ErrorStatus, Error: new IpcError("invalid_request", "Unsupported or invalid request."));
        var encoded = IpcJson.EncodeReplyFrame(response);
        if (encoded.IsEmpty)
        {
            if (id.Length > MaximumRequestId)
            {
                return;
            }

            response = new(id, ErrorStatus, Error: new("response_too_large", "Reply exceeds the transport limit. Check the command outcome before retrying."));
            encoded = IpcJson.SerializeResponse(response);
        }

        await IpcProtocol.WriteFrameAsync(pipe, header, encoded, cancellationToken).ConfigureAwait(false);

        // DisconnectNamedPipe discards unread bytes. Wait for the one-request client
        // to close its end after reading the response, bounded by the original deadline.
        if (await pipe.ReadAsync(header.AsMemory(0, 1), cancellationToken).ConfigureAwait(false) == 0)
        {
            try
            {
                _delivered?.Invoke(response);
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Command delivery observer failed ({0}).", exception.HResult);
            }
        }
    }

    /// <summary>Closes pipe handles after all asynchronous operations have stopped.</summary>
    /// <param name="pipes">The fully or partially created pipe set.</param>
    private static void DisposePipes(NamedPipeServerStream[] pipes)
    {
        foreach (var pipe in pipes)
        {
            pipe?.Dispose();
        }
    }

    /// <summary>Checks the client's Windows session.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out int clientSessionId);

    /// <summary>Checks the client against the current process session.</summary>
    /// <param name="pipe">The connected pipe.</param>
    /// <returns>Whether the client belongs to the current session.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsClientInCurrentSession(SafePipeHandle pipe) =>
        IsClientInSession(pipe, Endpoint.ProcessSessionId);

    /// <summary>Validates envelope limits before handing off commands.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The operation result.</returns>
    private static bool IsValid(IpcRequest? request)
    {
        const int MaximumCommand = 64;
        const int MaximumArgumentLength = 8_192;
        if (request is null || request.Version != 1 || string.IsNullOrWhiteSpace(request.RequestId) || request.RequestId.Length > MaximumRequestId)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.Command) || request.Command.Length > MaximumCommand || request.Arguments is null)
        {
            return false;
        }

        return !Array.Exists(request.Arguments, static argument => argument is null || argument.Length > MaximumArgumentLength);
    }

    /// <summary>Services connections on one lane and replaces a broken listener without replaying the request.</summary>
    /// <param name="pipes">Instances owned by this server run.</param>
    /// <param name="index">Exclusive lane index.</param>
    /// <param name="name">Local endpoint.</param>
    /// <param name="security">Original access rules.</param>
    /// <param name="cancellationToken">Server shutdown.</param>
    /// <returns>Completion when the lane stops.</returns>
    private async Task ServeAsync(NamedPipeServerStream[] pipes, int index, string name, PipeSecurity security, CancellationToken cancellationToken)
    {
        var header = new byte[sizeof(int)];
        while (!cancellationToken.IsCancellationRequested)
        {
            var pipe = pipes[index];
            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(TransportTimeoutSeconds));
                    if (_isClientInSession(pipe.SafePipeHandle))
                    {
                        await ProcessRequestAsync(header, pipe, deadline.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is IOException or JsonException or OperationCanceledException)
                {
                    // A malformed, disconnected or expired connection still needs a reset.
                }

                Disconnect(pipe);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                const int RecoveryDelayMilliseconds = 50;
                await Task.Delay(RecoveryDelayMilliseconds, CancellationToken.None).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                Trace.TraceWarning("Replacing command listener {0} after transport failure ({1}).", index, exception.HResult);
                ReplacePipe(pipes, index, name, security);
            }
        }
    }

    /// <summary>Replaces an idle broken instance under the ownership lock. Failure stops the run.</summary>
    /// <param name="pipes">Owned instances.</param>
    /// <param name="index">Failed lane.</param>
    /// <param name="name">Local endpoint.</param>
    /// <param name="security">Original access rules.</param>
    private void ReplacePipe(NamedPipeServerStream[] pipes, int index, string name, PipeSecurity security)
    {
        lock (_repair)
        {
            pipes[index].Dispose();
            pipes[index] = OpenPipe(name, security, false);
        }
    }

    /// <summary>Keeps a slot until the host callback actually completes.</summary>
    /// <param name="request">Validated envelope.</param>
    /// <param name="cancellationToken">Transport cancellation.</param>
    /// <returns>The callback response.</returns>
    private async Task<IpcResponse> DispatchAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        if (!await CallbackSlots.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return new(request.RequestId, ErrorStatus, Error: new("busy", "All command handlers are occupied."));
        }

        try
        {
            return await _handler(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HandlerFailure(request, exception);
        }
        finally
        {
            _ = CallbackSlots.Release();
        }
    }
}
