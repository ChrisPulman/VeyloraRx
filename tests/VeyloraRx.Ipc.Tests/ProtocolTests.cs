// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;

using VeyloraRx.Ipc;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Exercises wire boundaries and local logon transport.</summary>
[NotInParallel]
public sealed class ProtocolTests
{
    /// <summary>Status topic.</summary>
    private const string StatusCommand = "status";

    /// <summary>Round trips Unicode at the framing boundary.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task FramesRoundTrip()
    {
        await using var stream = new MemoryStream();
        var bytes = "@terminal 日本語"u8.ToArray();
        await IpcProtocol.WriteFrameAsync(stream, new byte[sizeof(int)], bytes, CancellationToken.None);
        stream.Position = 0;
        var actual = await IpcProtocol.ReadFrameAsync(stream, new byte[sizeof(int)], CopyFrame, CancellationToken.None);
        await Assert.That(actual.AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Accepts the maximum frame and detects a truncated payload.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task MaximumAndTruncatedFrames()
    {
        await using var stream = new MemoryStream();
        var bytes = new byte[IpcProtocol.MaximumFrameLength];
        await IpcProtocol.WriteFrameAsync(stream, new byte[sizeof(int)], bytes, CancellationToken.None);
        stream.Position = 0;
        var frame = await IpcProtocol.ReadFrameAsync(stream, new byte[sizeof(int)], CopyFrame, CancellationToken.None);
        await Assert.That(frame.Length).IsEqualTo(IpcProtocol.MaximumFrameLength);
        stream.SetLength(stream.Length - 1);
        stream.Position = 0;
        await Assert.That(async () => await IpcProtocol.ReadFrameAsync(stream, new byte[sizeof(int)], CopyFrame, CancellationToken.None)).Throws<EndOfStreamException>();
        await Assert.That(static async () => await IpcClient.SendAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects attacker lengths before allocating payload storage.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(65_537)]
    public async Task RejectsLengths(int length)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);
        await using var stream = new MemoryStream(header);
        await Assert.That(async () => await IpcProtocol.ReadFrameAsync(stream, new byte[sizeof(int)], CopyFrame, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid outgoing sizes.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(65_537)]
    public async Task RejectsOutgoing(int length)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await IpcProtocol.WriteFrameAsync(stream, new byte[sizeof(int)], new byte[length], CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Exchanges a request with the actual protected named pipe.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ExchangesCurrentLogonRequest()
    {
        const int DeadlineSeconds = 20;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(DeadlineSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        using var process = Process.GetCurrentProcess();
        var delivered = new TaskCompletionSource<IpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new IpcServer(
            static (request, _) => ValueTask.FromResult(new IpcResponse(request.Command == "mismatch" ? "other" : request.RequestId, "ok", 1, request.Command)),
            response => delivered.TrySetResult(response)) { IsolatedEndpoint = name };
        var serving = server.RunAsync(cancellation.Token);
        try
        {
            var reply = await IpcClient.SendAsync(new(1, "test", StatusCommand, []), name, process.SessionId, CancellationToken.None);
            await Assert.That(await delivered.Task.WaitAsync(cancellation.Token)).IsEqualTo(reply);
            await Assert.That(reply.Status).IsEqualTo("ok");
            await Assert.That(reply.Result).IsEqualTo(StatusCommand);
            await Assert.That(IpcProtocol.FormatResponse(reply)).Contains("\"requestId\":\"test\"");
            await Assert.That(async () => await IpcClient.SendAsync(new(1, "correlation", "mismatch", []), name, process.SessionId, cancellation.Token)).Throws<InvalidDataException>();
            const int UnsupportedVersion = 2;
            const int ExcessiveCount = 129;
            const int LongCommand = 65;
            const int LongArgument = 8_193;
            var invalidRequests = new IpcRequest[]
            {
                new(UnsupportedVersion, "wrong-version", StatusCommand, []),
                new(1, string.Empty, StatusCommand, []),
                new(1, new string('a', ExcessiveCount), StatusCommand, []),
                new(1, "empty-command", string.Empty, []),
                new(1, "long-command", new string('a', LongCommand), []),
                new(1, "missing-arguments", StatusCommand, null!),
                new(1, "many-arguments", StatusCommand, new string[ExcessiveCount]),
                new(1, "null-argument", StatusCommand, [null!]),
                new(1, "long-argument", StatusCommand, [new string('a', LongArgument)]),
            };
            foreach (var invalid in invalidRequests)
            {
                var rejected = await IpcClient.SendAsync(invalid, name, process.SessionId, CancellationToken.None);
                await Assert.That(rejected.Error?.Code).IsEqualTo("invalid_request");
            }

            await RejectsDuplicateHost(name, cancellation.Token);

            await using (var malformed = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                await malformed.ConnectAsync(cancellation.Token);
                await IpcProtocol.WriteFrameAsync(malformed, new byte[sizeof(int)], "{bad-json}"u8.ToArray(), cancellation.Token);
            }

            await using var empty = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await empty.ConnectAsync(cancellation.Token);
            await IpcProtocol.WriteFrameAsync(empty, new byte[sizeof(int)], "null"u8.ToArray(), cancellation.Token);
            var rejectedFrame = await IpcProtocol.ReadFrameAsync(empty, new byte[sizeof(int)], CopyFrame, cancellation.Token);
            await Assert.That(System.Text.Encoding.UTF8.GetString(rejectedFrame)).Contains("invalid_request");
            await empty.WriteAsync(new byte[1], cancellation.Token);
        }
        finally
        {
            await cancellation.CancelAsync();
            await serving;
        }
    }

    /// <summary>Rejects a denied native identity and contains an unexpected host failure.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsSessionAndSurfacesHandlerFailure()
    {
        const int DeadlineSeconds = 20;
        using var deniedCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(DeadlineSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var sessionChecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var denied = new IpcServer(
            static (_, _) => throw new InvalidOperationException("A rejected client must never reach the handler."),
            null,
            handle =>
            {
                _ = sessionChecked.TrySetResult();
                return false;
            }) { IsolatedEndpoint = name };
        var denying = denied.RunAsync(deniedCancellation.Token);
        try
        {
            await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(deniedCancellation.Token);
            await sessionChecked.Task.WaitAsync(deniedCancellation.Token);
        }
        finally
        {
            await deniedCancellation.CancelAsync();
            await denying;
        }

        using var failedCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(DeadlineSeconds));
        var failing = new IpcServer(static (_, _) => ValueTask.FromException<IpcResponse>(new InvalidOperationException("Handler failed."))) { IsolatedEndpoint = name };
        var failed = failing.RunAsync(failedCancellation.Token);
        try
        {
            await using var failingClient = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await failingClient.ConnectAsync(failedCancellation.Token);
            await IpcProtocol.WriteFrameAsync(failingClient, new byte[sizeof(int)], IpcJson.SerializeRequest(new(1, "failure", StatusCommand, [])), failedCancellation.Token);
            var response = IpcClient.ValidateResponse(await IpcProtocol.ReadFrameAsync(failingClient, new byte[sizeof(int)], IpcJson.ParseResponse, failedCancellation.Token), "failure");
            await Assert.That(response.Error?.Code).IsEqualTo("handler_failed");
            await Assert.That(failed.IsCompleted).IsFalse();
        }
        finally
        {
            await failedCancellation.CancelAsync();
            await failed;
        }
    }

    /// <summary>Allows a host to omit a delivery observer.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task AllowsAbsentDeliveryObserver()
    {
        await using var exchange = new MemoryStream();
        await IpcProtocol.WriteFrameAsync(exchange, new byte[sizeof(int)], IpcJson.SerializeRequest(new(1, "memory", StatusCommand, [])), CancellationToken.None);
        var responseOffset = exchange.Position;
        exchange.Position = 0;
        var server = new IpcServer(static (request, _) => ValueTask.FromResult(new IpcResponse(request.RequestId, "ok")));
        var header = new byte[sizeof(int)];
        Array.Fill(header, byte.MaxValue);
        await using var truncated = new MemoryStream([1]);
        await Assert.That(() => server.ProcessRequestAsync(header, truncated, CancellationToken.None)).Throws<EndOfStreamException>();
        await server.ProcessRequestAsync(header, exchange, CancellationToken.None);
        exchange.Position = responseOffset;
        var response = await IpcProtocol.ReadFrameAsync(exchange, new byte[sizeof(int)], IpcJson.ParseResponse, CancellationToken.None);
        await Assert.That(response!.Status).IsEqualTo("ok");
        await Assert.That(response.RequestId).IsEqualTo("memory");
    }

    /// <summary>Checks exclusive ownership of an isolated endpoint.</summary>
    /// <param name="name">The test endpoint.</param>
    /// <param name="cancellationToken">The test deadline.</param>
    /// <returns>The verification task.</returns>
    private static async Task RejectsDuplicateHost(string name, CancellationToken cancellationToken)
    {
        var duplicate = new IpcServer(static (request, _) => ValueTask.FromResult(new IpcResponse(request.RequestId, "ok"))) { IsolatedEndpoint = name };
        await Assert.That(async () => await duplicate.RunAsync(cancellationToken)).Throws<IOException>();
    }

    /// <summary>Copies a borrowed frame for assertions after its release.</summary>
    /// <param name="frame">Declared bytes.</param>
    /// <returns>Owned payload.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] CopyFrame(ReadOnlyMemory<byte> frame) => frame.ToArray();
}
