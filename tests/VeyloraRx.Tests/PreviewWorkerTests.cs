// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Threading.Channels;
using VeyloraRx.Layout;

namespace VeyloraRx.Tests;

/// <summary>Checks preview lifetime and bounded delivery with simulated compositor calls.</summary>
public sealed class PreviewWorkerTests
{
    /// <summary>Deadline for synthetic worker handshakes.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Available panel space for the first request.</summary>
    private static readonly DisplayBounds First = new(1, 1, 100, 100);

    /// <summary>Available panel space for the replacement request.</summary>
    private static readonly DisplayBounds Latest = new(1, 1, 200, 200);

    /// <summary>A blocked native call does not prevent replacement and only the newest input survives.</summary>
    /// <returns>Request order and visible result assertions.</returns>
    [Test]
    public async Task CoalescesWhileNativeCallIsBlocked()
    {
        const int IntermediateSource = 2;
        const int FinalSource = 3;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var proceed = new ManualResetEventSlim();
        var requests = new ConcurrentQueue<nint>();
        var completions = Channel.CreateUnbounded<Action>();
        var visible = new List<DisplayBounds>();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waited = false;
        var worker = new PreviewWorker(
            1,
            (_, source, area) =>
            {
                requests.Enqueue(source);
                if (source == 1)
                {
                    entered.SetResult();
                    waited = proceed.Wait(Deadline);
                }

                return area;
            },
            () => released.SetResult(),
            callback => _ = completions.Writer.TryWrite(callback),
            visible.Add);

        try
        {
            worker.Request(1, First);
            await entered.Task.WaitAsync(Deadline);
            worker.Request(IntermediateSource, First);
            const int Replacements = 4096;
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Replacements; i++)
            {
                worker.Request(IntermediateSource, First);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            worker.Request(FinalSource, Latest);
            await Assert.That(allocated).IsEqualTo(0L);
            await Assert.That(worker.IsIdle).IsFalse();
            await Assert.That(visible).IsEmpty();
        }
        finally
        {
            proceed.Set();
        }

        var completion = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await WaitUntilIdle(worker);
        completion();
        await Assert.That(waited).IsTrue();
        await Assert.That(string.Join(',', requests)).IsEqualTo("1,3");
        await Assert.That(visible.Count).IsEqualTo(1);
        await Assert.That(visible[0]).IsEqualTo(Latest);
        worker.Dispose();
        await released.Task.WaitAsync(Deadline);
    }

    /// <summary>A pending owner notification always reads the newest completed result.</summary>
    /// <returns>One notification and latest placement assertions.</returns>
    [Test]
    public async Task CoalescesQueuedCompletions()
    {
        const int NextSource = 2;
        var completions = Channel.CreateUnbounded<Action>();
        var visible = new List<DisplayBounds>();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new PreviewWorker(
            1,
            static (_, _, area) => area,
            () => released.SetResult(),
            callback => _ = completions.Writer.TryWrite(callback),
            visible.Add);
        worker.Request(1, First);
        var completion = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await WaitUntilIdle(worker);
        worker.Request(NextSource, Latest);
        await WaitUntilIdle(worker);
        await Assert.That(completions.Reader.Count).IsEqualTo(0);
        completion();
        await Assert.That(visible.Count).IsEqualTo(1);
        await Assert.That(visible[0]).IsEqualTo(Latest);
        worker.Request(1, First);
        var next = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await WaitUntilIdle(worker);
        next();
        await Assert.That(visible.Count).IsEqualTo(NextSource);
        await Assert.That(visible[1]).IsEqualTo(First);
        worker.Dispose();
        await released.Task.WaitAsync(Deadline);
    }

    /// <summary>Hiding invalidates a result already waiting in the owner queue.</summary>
    /// <returns>No stale presentation and explicit withdrawal assertions.</returns>
    [Test]
    public async Task HideInvalidatesQueuedResult()
    {
        var requests = new ConcurrentQueue<nint>();
        var completions = Channel.CreateUnbounded<Action>();
        var visible = new List<DisplayBounds>();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new PreviewWorker(
            1,
            (_, source, area) =>
            {
                requests.Enqueue(source);
                return area;
            },
            () => released.SetResult(),
            callback => _ = completions.Writer.TryWrite(callback),
            visible.Add);
        worker.Request(1, First);
        var completion = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await WaitUntilIdle(worker);
        worker.Request(0, default);
        await WaitUntilIdle(worker);
        completion();
        await Assert.That(visible).IsEmpty();
        await Assert.That(string.Join(',', requests)).IsEqualTo("1,0");
        worker.Dispose();
        await released.Task.WaitAsync(Deadline);
    }

    /// <summary>Stopping a blocked operation returns immediately and releases only when that call returns.</summary>
    /// <returns>No presentation after disposal and one final release assertions.</returns>
    [Test]
    public async Task StopWaitsOnWorkerWithoutBlockingCaller()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var proceed = new ManualResetEventSlim();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releases = 0;
        var calls = 0;
        var posts = 0;
        var waited = false;
        var worker = new PreviewWorker(
            1,
            (_, _, area) =>
            {
                _ = Interlocked.Increment(ref calls);
                entered.SetResult();
                waited = proceed.Wait(Deadline);
                return area;
            },
            () =>
            {
                _ = Interlocked.Increment(ref releases);
                released.SetResult();
            },
            _ => Interlocked.Increment(ref posts),
            static _ => { });

        try
        {
            worker.Request(1, First);
            await entered.Task.WaitAsync(Deadline);
            worker.Request(1, Latest);
            worker.Dispose();
            worker.Dispose();
            worker.Request(1, First);
            await Assert.That(released.Task.IsCompleted).IsFalse();
        }
        finally
        {
            proceed.Set();
        }

        await released.Task.WaitAsync(Deadline);
        await Assert.That(waited).IsTrue();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(posts).IsEqualTo(0);
        await Assert.That(releases).IsEqualTo(1);
    }

    /// <summary>Disposing after a successful native call invalidates its queued completion.</summary>
    /// <returns>No late result presentation assertions.</returns>
    [Test]
    public async Task StopInvalidatesQueuedResult()
    {
        var completions = Channel.CreateUnbounded<Action>();
        var visible = new List<DisplayBounds>();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new PreviewWorker(
            1,
            static (_, _, area) => area,
            () => released.SetResult(),
            callback => _ = completions.Writer.TryWrite(callback),
            visible.Add);
        worker.Request(1, First);
        var completion = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        await WaitUntilIdle(worker);
        worker.Dispose();
        await released.Task.WaitAsync(Deadline);
        completion();
        await Assert.That(visible).IsEmpty();
    }

    /// <summary>Owner callbacks can enqueue another selection after the worker has finished.</summary>
    /// <returns>Both visible selections and one release assertions.</returns>
    [Test]
    public async Task PresentationCanRequestNextPreview()
    {
        var completions = Channel.CreateUnbounded<Action>();
        var visible = new List<DisplayBounds>();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        PreviewWorker? current = null;
        var worker = new PreviewWorker(
            1,
            static (_, _, area) => area,
            () => released.SetResult(),
            callback => _ = completions.Writer.TryWrite(callback),
            area =>
            {
                visible.Add(area);
                if (area == First)
                {
                    current!.Request(1, Latest);
                }
            });
        current = worker;
        worker.Request(1, First);
        var first = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        first();
        var next = await completions.Reader.ReadAsync().AsTask().WaitAsync(Deadline);
        next();
        const int Expected = 2;
        await Assert.That(visible.Count).IsEqualTo(Expected);
        await Assert.That(visible[0]).IsEqualTo(First);
        await Assert.That(visible[1]).IsEqualTo(Latest);
        worker.Dispose();
        await released.Task.WaitAsync(Deadline);
    }

    /// <summary>Waits for the synthetic operation and its result bookkeeping to complete.</summary>
    /// <param name="worker">Preview dispatcher under test.</param>
    /// <returns>Completion after the worker is idle.</returns>
    /// <exception cref="OperationCanceledException">The synthetic callback did not finish within its deadline.</exception>
    private static async Task WaitUntilIdle(PreviewWorker worker)
    {
        using var deadline = new CancellationTokenSource(Deadline);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1));
        while (!worker.IsIdle)
        {
            _ = await timer.WaitForNextTickAsync(deadline.Token);
        }
    }
}
