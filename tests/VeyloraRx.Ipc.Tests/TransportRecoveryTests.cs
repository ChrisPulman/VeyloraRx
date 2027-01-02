// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Exercises transport recovery using isolated local endpoints.</summary>
public sealed class TransportRecoveryTests
{
    /// <summary>Independent upper bound on the test, longer than the transport deadline.</summary>
    private const int TestSeconds = 20;

    /// <summary>Read-only request used to prove recovery.</summary>
    private const string Status = "status";

    /// <summary>A bad length closes only the affected connection.</summary>
    /// <returns>Checks that only valid requests reach the handler.</returns>
    [Test]
    public async Task Server_InvalidLengths_ContinuesServing()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var calls = 0;
        var server = new IpcServer((request, token) =>
        {
            _ = Interlocked.Increment(ref calls);
            return ValueTask.FromResult(new IpcResponse(request.RequestId, "ok"));
        }) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        try
        {
            var lengths = new[] { 0, -1, IpcProtocol.MaximumFrameLength + 1 };
            using var process = Process.GetCurrentProcess();
            foreach (var length in lengths)
            {
                await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(lifetime.Token);
                var header = new byte[sizeof(int)];
                BinaryPrimitives.WriteInt32LittleEndian(header, length);
                await pipe.WriteAsync(header, lifetime.Token);
                await Assert.That(await pipe.ReadAsync(header, lifetime.Token)).IsEqualTo(0);
                var response = await IpcClient.SendAsync(new(1, "next", Status, []), name, process.SessionId, lifetime.Token);
                await Assert.That(response.Status).IsEqualTo("ok");
            }

            await Assert.That(calls).IsEqualTo(lengths.Length);
        }
        finally
        {
            await lifetime.CancelAsync();
            await serving;
        }
    }

    /// <summary>Limits encoded replies and preserves every listener after repeated oversized results.</summary>
    /// <returns>Checks fallback delivery and continued service.</returns>
    [Test]
    [NotInParallel]
    public async Task Server_OversizedReplies_ContinuesServing()
    {
        const int EscapedLength = 12_000;
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var token = lifetime.Token;
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var huge = new string('a', IpcProtocol.MaximumFrameLength + 1);
        var large = new string('日', EscapedLength);
        var delivered = System.Threading.Channels.Channel.CreateBounded<IpcResponse>(1);
        var server = new IpcServer(
            (request, _) => new(new IpcResponse(request.RequestId, "handed_off", Result: request.Command switch { Status => Status, "huge" => huge, _ => large })),
            response => delivered.Writer.TryWrite(response)) { IsolatedEndpoint = name };
        var serving = server.RunAsync(token);
        try
        {
            for (var i = 0; i <= IpcServer.ClientLimit; i++)
            {
                var response = await IpcClient.SendAsync(new(1, $"oversize-{i}", i == 0 ? "huge" : "large", []), name, Endpoint.ProcessSessionId, token);
                await Assert.That(response.Error?.Code).IsEqualTo("response_too_large");
                await Assert.That(await delivered.Reader.ReadAsync(token)).IsEqualTo(response);
            }

            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(token);
            var raw = System.Text.Encoding.UTF8.GetBytes($"{{\"requestId\":\"{large}\"}}");
            await IpcProtocol.WriteFrameAsync(pipe, new byte[sizeof(int)], raw, token);
            await Assert.That(await pipe.ReadAsync(new byte[1], token)).IsEqualTo(0);
            var next = await IpcClient.SendAsync(new(1, "next", Status, []), name, Endpoint.ProcessSessionId, token);
            await Assert.That(next.Result).IsEqualTo(Status);
        }
        finally
        {
            await lifetime.CancelAsync();
            await serving;
        }
    }

    /// <summary>All eight handlers can outlive their pipes without causing false delivery.</summary>
    /// <returns>Deadline, release and reconnection checks.</returns>
    [Test]
    [NotInParallel]
    public async Task Server_AllHandlersStalled_ExpiresAndRecovers()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refused = new TaskCompletionSource<IpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered = new TaskCompletionSource<IpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = 0;
        async ValueTask<IpcResponse> Handle(IpcRequest request, CancellationToken token)
        {
            if (request.Command == Status)
            {
                return new(request.RequestId, "ok");
            }

            Action signal = () =>
            {
                if (Interlocked.Increment(ref canceled) == IpcServer.ClientLimit)
                {
                    _ = expired.TrySetResult();
                }
            };
            await using var registration = token.UnsafeRegister(static state => ((Action)state!).Invoke(), signal);
            await release.Task;
            return new(request.RequestId, "handed_off");
        }

        void Delivered(IpcResponse response) => _ = (response.Error is null ? delivered : refused).TrySetResult(response);

        var server = new IpcServer(Handle, Delivered) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        var clients = new NamedPipeClientStream[IpcServer.ClientLimit];
        try
        {
            await FillLanes(name, clients, lifetime.Token);
            await expired.Task.WaitAsync(lifetime.Token);
            foreach (var pipe in clients)
            {
                await Assert.That(await pipe.ReadAsync(new byte[1], lifetime.Token)).IsEqualTo(0);
            }

            await Assert.That(delivered.Task.IsCompleted).IsFalse();
            var reply = await CheckSaturation(name, release, refused.Task, lifetime.Token);
            await Assert.That(reply.Status).IsEqualTo("ok");
            await Assert.That(await delivered.Task.WaitAsync(lifetime.Token)).IsEqualTo(reply);
        }
        finally
        {
            _ = release.TrySetResult();
            await lifetime.CancelAsync();
            foreach (var client in clients)
            {
                if (client is not null)
                {
                    await client.DisposeAsync();
                }
            }

            await serving;
        }
    }

    /// <summary>A server that accepts and reads without replying cannot retain the caller indefinitely.</summary>
    /// <returns>Client timeout and disconnect checks.</returns>
    [Test]
    public async Task Client_SilentServer_CancelsWithoutRetry()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var connected = server.WaitForConnectionAsync(lifetime.Token);
        var sending = IpcClient.SendAsync(new(1, "silent", Status, []), name, Endpoint.ProcessSessionId, lifetime.Token).AsTask();
        await connected;
        var payload = await IpcProtocol.ReadFrameAsync(server, new byte[sizeof(int)], IpcJson.ParseRequest, lifetime.Token);
        await Assert.That(payload?.RequestId).IsEqualTo("silent");
        await Assert.That(async () => await sending).Throws<OperationCanceledException>();
        await Assert.That(lifetime.IsCancellationRequested).IsFalse();
        await Assert.That(await server.ReadAsync(new byte[1], lifetime.Token)).IsEqualTo(0);
    }

    /// <summary>Incomplete frames expire without reaching the command handler.</summary>
    /// <returns>Real pipe deadline checks.</returns>
    [Test]
    public async Task Server_IncompleteFrames_ClosesBothConnections()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var server = new IpcServer(static (_, _) => throw new InvalidOperationException()) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        try
        {
            await using var header = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await using var body = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await header.ConnectAsync(lifetime.Token);
            await body.ConnectAsync(lifetime.Token);
            await header.WriteAsync(new byte[1], lifetime.Token);
            await body.WriteAsync(BitConverter.GetBytes(IpcProtocol.MaximumFrameLength), lifetime.Token);
            await Assert.That(await header.ReadAsync(new byte[1], lifetime.Token)).IsEqualTo(0);
            await Assert.That(await body.ReadAsync(new byte[1], lifetime.Token)).IsEqualTo(0);
            await Assert.That(serving.IsCompleted).IsFalse();
        }
        finally
        {
            await lifetime.CancelAsync();
            await serving;
        }
    }

    /// <summary>Occupies each isolated lane with a synthetic command and keeps its pipe open.</summary>
    /// <param name="name">Test endpoint.</param>
    /// <param name="clients">Owned clients.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Completion of all writes.</returns>
    private static async Task FillLanes(string name, NamedPipeClientStream[] clients, CancellationToken token)
    {
        var frame = IpcJson.SerializeRequest(new(1, "stalled", "hold", []));
        for (var index = 0; index < clients.Length; index++)
        {
            var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            clients[index] = client;
            await client.ConnectAsync(token);
            await IpcProtocol.WriteFrameAsync(client, new byte[sizeof(int)], frame, token);
        }
    }

    /// <summary>Checks refusal before releasing callbacks and waits for the first available slot.</summary>
    /// <param name="name">Isolated endpoint.</param>
    /// <param name="release">Releases all stalled handlers.</param>
    /// <param name="refused">The correlated rejection delivered to the client.</param>
    /// <param name="token">Overall test deadline.</param>
    /// <returns>The first response after capacity becomes available.</returns>
    private static async Task<IpcResponse> CheckSaturation(string name, TaskCompletionSource release, Task<IpcResponse> refused, CancellationToken token)
    {
        var busy = await IpcClient.SendAsync(new(1, "overflow", Status, []), name, Endpoint.ProcessSessionId, token);
        await Assert.That(busy.RequestId).IsEqualTo("overflow");
        await Assert.That(busy.Error?.Code).IsEqualTo("busy");
        await Assert.That(await refused.WaitAsync(token)).IsEqualTo(busy);
        release.SetResult();
        IpcResponse reply;
        do
        {
            reply = await IpcClient.SendAsync(new(1, "recovered", Status, []), name, Endpoint.ProcessSessionId, token);
        }
        while (reply.Error?.Code == "busy");

        return reply;
    }
}
