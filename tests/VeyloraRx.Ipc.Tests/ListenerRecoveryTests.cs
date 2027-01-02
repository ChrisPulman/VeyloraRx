// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Verifies listener replacement on isolated endpoints without touching the running desktop.</summary>
[NotInParallel]
public sealed class ListenerRecoveryTests
{
    /// <summary>Bound on the entire scenario.</summary>
    private const int TestSeconds = 15;

    /// <summary>Read-only callback result.</summary>
    private const string Success = "ok";

    /// <summary>Read-only command.</summary>
    private const string Status = "status";

    /// <summary>Only the replacement can accept a request while the seven original peers remain connected.</summary>
    /// <returns>Verification of replacement, surviving clients and endpoint ownership.</returns>
    [Test]
    public async Task FailedReset_RestoresCapacityWithoutInterruptingPeers()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var token = lifetime.Token;
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var calls = 0;
        var resets = 0;
        void Reset(NamedPipeServerStream pipe)
        {
            if (Interlocked.Increment(ref resets) == 1)
            {
                throw new IOException("Reset failed.");
            }

            pipe.Disconnect();
        }

        var server = new IpcServer((request, tokenValue) =>
        {
            _ = Interlocked.Increment(ref calls);
            return Reply(request, tokenValue);
        }) { IsolatedEndpoint = name, Disconnect = Reset };
        var peers = new List<NamedPipeClientStream>();
        var serving = server.RunAsync(token);
        try
        {
            for (var i = 1; i < IpcServer.ClientLimit; i++)
            {
                var peer = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                peers.Add(peer);
                await peer.ConnectAsync(token);
            }

            await CheckReplies(name, peers[0], token);
            const int ExpectedCalls = 3;
            await Assert.That(calls).IsEqualTo(ExpectedCalls);
            await Assert.That(serving.IsCompleted).IsFalse();
        }
        finally
        {
            await lifetime.CancelAsync();
            foreach (var peer in peers)
            {
                await peer.DisposeAsync();
            }

            await serving;
        }

        await CheckEndpointReleased(name);
    }

    /// <summary>Failure to create a protected replacement stops the run and releases the endpoint.</summary>
    /// <returns>Verification that the server does not loop or leave stale handles.</returns>
    [Test]
    public async Task FailedReplacement_StopsAndReleasesEndpoint()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var opened = 0;
        var server = new IpcServer(Reply)
        {
            IsolatedEndpoint = name,
            Disconnect = static _ => throw new InvalidOperationException("Broken pipe state."),
            OpenPipe = (endpoint, security, first) =>
            {
                opened++;
                return opened > IpcServer.ClientLimit
                    ? throw new IOException("No replacement available.")
                    : IpcServer.CreatePipe(endpoint, security, first);
            },
        };
        var serving = server.RunAsync(lifetime.Token);
        var reply = await IpcClient.SendAsync(new(1, "initial", Status, []), name, Endpoint.ProcessSessionId, lifetime.Token);
        await Assert.That(reply.Status).IsEqualTo(Success);
        await Assert.That(() => serving).Throws<IOException>();
        await Assert.That(opened).IsEqualTo(IpcServer.ClientLimit + 1);
        await CheckEndpointReleased(name);
    }

    /// <summary>Shutdown wins over repair when a failed reset coincides with cancellation.</summary>
    /// <returns>Verification that no new listener opens during shutdown.</returns>
    [Test]
    public async Task FailedReset_DuringShutdown_DoesNotReopen()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var opened = 0;
        var server = new IpcServer(Reply)
        {
            IsolatedEndpoint = name,
            Disconnect = _ =>
            {
                lifetime.Cancel();
                throw new IOException("Shutdown.");
            },
            OpenPipe = (endpoint, security, first) =>
            {
                opened++;
                return IpcServer.CreatePipe(endpoint, security, first);
            },
        };
        var serving = server.RunAsync(lifetime.Token);
        var reply = await IpcClient.SendAsync(new(1, "closing", Status, []), name, Endpoint.ProcessSessionId, lifetime.Token);
        await Assert.That(reply.Status).IsEqualTo(Success);
        await serving;
        await Assert.That(opened).IsEqualTo(IpcServer.ClientLimit);
        await CheckEndpointReleased(name);
    }

    /// <summary>Checks the original and repaired lane plus one existing peer.</summary>
    /// <param name="name">Local endpoint.</param>
    /// <param name="peer">A peer connected before the failure.</param>
    /// <param name="token">Scenario deadline.</param>
    /// <returns>All replies correlated.</returns>
    private static async Task CheckReplies(string name, NamedPipeClientStream peer, CancellationToken token)
    {
        foreach (var id in new[] { "original", "replacement" })
        {
            var reply = await IpcClient.SendAsync(new(1, id, Status, []), name, Endpoint.ProcessSessionId, token);
            await Assert.That(reply.Status).IsEqualTo(Success);
        }

        var header = new byte[sizeof(int)];
        var frame = IpcJson.SerializeRequest(new(1, "peer", Status, []));
        await IpcProtocol.WriteFrameAsync(peer, header, frame, token);
        var response = await IpcProtocol.ReadFrameAsync(peer, header, IpcJson.ParseResponse, token);
        await Assert.That(response!.RequestId).IsEqualTo("peer");
        var duplicate = new IpcServer(Reply) { IsolatedEndpoint = name };
        await Assert.That(() => duplicate.RunAsync(token)).Throws<IOException>();
    }

    /// <summary>Proves no old listener or replacement retains the first-instance lease.</summary>
    /// <param name="name">Endpoint under test.</param>
    /// <returns>Completion of a new server run.</returns>
    private static async Task CheckEndpointReleased(string name)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestSeconds));
        var server = new IpcServer(Reply) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        await lifetime.CancelAsync();
        await serving;
    }

    /// <summary>Returns a correlated reply.</summary>
    /// <param name="request">Client request.</param>
    /// <param name="token">Transport deadline.</param>
    /// <returns>Success response.</returns>
    private static ValueTask<IpcResponse> Reply(IpcRequest request, CancellationToken token) =>
        new(new IpcResponse(request.RequestId, Success));
}
