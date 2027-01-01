// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ipc.Tests;

/// <summary>Checks listener survival after command and delivery callback failures.</summary>
public sealed class HandlerRecoveryTests
{
    /// <summary>Bounds isolated endpoint tests.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>Handler faults release capacity and preserve all listening lanes.</summary>
    /// <returns>Correlated errors and successful follow-up checks.</returns>
    [Test]
    [NotInParallel]
    public async Task HandlerFailuresPreserveService()
    {
        using var lifetime = new CancellationTokenSource(Deadline);
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        var calls = 0;
        const int OtherCommands = 2;
        ValueTask<IpcResponse> Handle(IpcRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref calls);
            return request.Command switch
            {
                "sync" => throw new InvalidOperationException("private host failure"),
                "async" => ValueTask.FromException<IpcResponse>(new IOException("private device failure")),
                "cancel" => ValueTask.FromCanceled<IpcResponse>(new(true)),
                _ => new(new IpcResponse(request.RequestId, "ok")),
            };
        }

        var server = new IpcServer(Handle) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        try
        {
            string[] commands = ["sync", "async"];
            for (var attempt = 0; attempt <= IpcServer.ClientLimit; attempt++)
            {
                foreach (var command in commands)
                {
                    var response = await IpcClient.SendAsync(new(1, command, command, []), name, Endpoint.ProcessSessionId, lifetime.Token);
                    await Assert.That(response.RequestId).IsEqualTo(command);
                    await Assert.That(response.Error?.Code).IsEqualTo("handler_failed");
                    await Assert.That(response.Error?.Message).IsEqualTo("The command outcome could not be confirmed. Check its state before retrying.");
                }
            }

            await Assert.That(async () => await IpcClient.SendAsync(new(1, "cancel", "cancel", []), name, Endpoint.ProcessSessionId, lifetime.Token)).Throws<EndOfStreamException>();
            var healthy = await IpcClient.SendAsync(new(1, "next", "status", []), name, Endpoint.ProcessSessionId, lifetime.Token);
            await Assert.That(healthy.Status).IsEqualTo("ok");
            await Assert.That(calls).IsEqualTo(((IpcServer.ClientLimit + 1) * commands.Length) + OtherCommands);
            await Assert.That(serving.IsCompleted).IsFalse();
        }
        finally
        {
            await lifetime.CancelAsync();
            await serving;
        }
    }

    /// <summary>A failed delivery observer cannot tear down subsequent command listeners.</summary>
    /// <returns>Delivered responses and a healthy server check.</returns>
    [Test]
    public async Task DeliveryObserverFailurePreservesService()
    {
        using var lifetime = new CancellationTokenSource(Deadline);
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        using var delivered = new SemaphoreSlim(0);
        var server = new IpcServer(
            static (request, _) => new(new IpcResponse(request.RequestId, "ok")),
            response =>
            {
                _ = delivered.Release();
                throw new InvalidOperationException("private observer failure");
            }) { IsolatedEndpoint = name };
        var serving = server.RunAsync(lifetime.Token);
        try
        {
            for (var attempt = 0; attempt <= IpcServer.ClientLimit; attempt++)
            {
                var response = await IpcClient.SendAsync(new(1, "next", "status", []), name, Endpoint.ProcessSessionId, lifetime.Token);
                await Assert.That(response.Status).IsEqualTo("ok");
                await delivered.WaitAsync(lifetime.Token);
            }

            await Assert.That(serving.IsCompleted).IsFalse();
        }
        finally
        {
            await lifetime.CancelAsync();
            await serving;
        }
    }
}
