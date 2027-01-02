// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ipc;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Checks command retention independently of the desktop message pump.</summary>
public sealed class CommandQueueTests
{
    /// <summary>Failed commands complete their own reply and leave the owner available for the next action.</summary>
    /// <returns>The two correlated replies.</returns>
    [Test]
    public async Task Submit_OwnerThrows_ContinuesWithoutReplay()
    {
        var inbox = new Queue<Action>();
        const int ExpectedCalls = 2;
        var calls = 0;
        var queue = new CommandQueue(inbox.Enqueue, (request, _) =>
        {
            calls++;
            return calls == 1 ? throw new InvalidOperationException("private path") : new(request.RequestId, "ok");
        });
        var request = new IpcRequest(1, "first", "status", []);
        var failed = queue.Submit(request, 0, CancellationToken.None);
        var next = queue.Submit(request with { RequestId = "second" }, 0, CancellationToken.None);
        inbox.Dequeue()();
        await Assert.That(failed.IsCompletedSuccessfully).IsTrue();
        var reply = await failed;
        await Assert.That(reply.RequestId).IsEqualTo(request.RequestId);
        await Assert.That(reply.Error?.Code).IsEqualTo("handler_failed");
        await Assert.That(reply.Error!.Message).DoesNotContain("private path");
        inbox.Dequeue()();
        await Assert.That((await next).RequestId).IsEqualTo("second");
        await Assert.That(calls).IsEqualTo(ExpectedCalls);
    }

    /// <summary>Expiry after execution starts cancels the caller without replaying the operation.</summary>
    /// <returns>The observed cancellation and subsequent dispatch.</returns>
    [Test]
    public async Task Submit_DeadlineDuringExecution_DoesNotReplay()
    {
        using var deadline = new CancellationTokenSource();
        var inbox = new Queue<Action>();
        var executed = new List<string>();
        var queue = new CommandQueue(inbox.Enqueue, (request, _) =>
        {
            executed.Add(request.RequestId);
            deadline.Cancel();
            return new(request.RequestId, "ok");
        });
        var request = new IpcRequest(1, "started", "files", []);
        var started = queue.Submit(request, 0, deadline.Token).AsTask();
        inbox.Dequeue()();
        await Assert.That(started.IsCanceled).IsTrue();
        var next = queue.Submit(request with { RequestId = "next" }, 1, CancellationToken.None);
        inbox.Dequeue()();
        await Assert.That((await next).RequestId).IsEqualTo("next");
        await Assert.That(string.Join(',', executed)).IsEqualTo("started,next");
        await Assert.That(inbox.Count).IsEqualTo(0);
    }

    /// <summary>Verifies expired work cannot grow the queue, run later or consume a fresh command.</summary>
    /// <returns>Observed outcomes.</returns>
    [Test]
    public async Task Submit_ExpiredBatch_RecoversInOrder()
    {
        var inbox = new Queue<Action>();
        var executed = 0;
        var queue = new CommandQueue(inbox.Enqueue, (request, generation) =>
        {
            executed++;
            return new(request.RequestId, "ok", generation);
        });
        using var deadline = new CancellationTokenSource();
        var batch = new Task<IpcResponse>[IpcServer.ClientLimit];
        var request = new IpcRequest(1, "expired", "resume", []);
        for (var index = 0; index < batch.Length; index++)
        {
            batch[index] = queue.Submit(request, 0, deadline.Token).AsTask();
        }

        await deadline.CancelAsync();
        var refusal = queue.Submit(request with { RequestId = "overflow" }, 0, CancellationToken.None);
        await Assert.That(refusal.IsCompletedSuccessfully).IsTrue();
        var error = await refusal;
        await Assert.That(error.RequestId).IsEqualTo("overflow");
        await Assert.That(error.Error?.Code).IsEqualTo("busy");
        await Assert.That(inbox.Count).IsEqualTo(batch.Length);
        inbox.Dequeue()();
        var fresh = queue.Submit(request with { RequestId = "fresh" }, 1, CancellationToken.None);
        while (inbox.TryDequeue(out var action))
        {
            action();
        }

        foreach (var expired in batch)
        {
            await Assert.That(expired.IsCanceled).IsTrue();
        }

        await Assert.That(executed).IsEqualTo(1);
        await Assert.That(await fresh).IsEqualTo(new("fresh", "ok", 1));
    }

    /// <summary>Verifies a pre-canceled caller posts no callback and retains no slot.</summary>
    /// <returns>Cancellation assertions.</returns>
    [Test]
    public async Task Submit_CanceledBeforeArrival_SkipsPost()
    {
        var inbox = new Queue<Action>();
        var queue = new CommandQueue(inbox.Enqueue, static (_, _) => throw new InvalidOperationException());
        var canceled = queue.Submit(new(1, "late", "resume", []), 0, new(true));
        await Assert.That(canceled.IsCanceled).IsTrue();
        await Assert.That(inbox.Count).IsEqualTo(0);
    }

    /// <summary>Verifies shutdown releases all waiters and stale notifications do nothing.</summary>
    /// <returns>Observed outcomes.</returns>
    [Test]
    public async Task Stop_PendingCommand_RefusesFurtherWork()
    {
        var inbox = new Queue<Action>();
        var queue = new CommandQueue(inbox.Enqueue, static (_, _) => throw new InvalidOperationException());
        var request = new IpcRequest(1, "stop", "quit", []);
        var pending = queue.Submit(request, 0, CancellationToken.None);
        queue.Stop();
        inbox.Dequeue()();
        queue.Stop();
        await Assert.That((await pending).Error?.Code).IsEqualTo("busy");
        await Assert.That((await queue.Submit(request, 0, CancellationToken.None)).Error?.Code).IsEqualTo("busy");
        await Assert.That(inbox.Count).IsEqualTo(0);
    }
}
