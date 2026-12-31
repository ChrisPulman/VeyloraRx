// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks bounded, coalesced owner-thread wakeups.</summary>
public sealed class WorkerInboxTests
{
    /// <summary>Number of callbacks in a full batch.</summary>
    private const int Batch = 16;

    /// <summary>Checks startup, failure recovery and reentrant publication at the batch boundary.</summary>
    /// <returns>Delivery assertions.</returns>
    [Test]
    public async Task RetryAndContinue()
    {
        const int ExpectedPosts = 3;
        var posts = new List<nint>();
        var inbox = new WorkerInbox(window =>
        {
            posts.Add(window);
            return posts.Count > 1;
        });
        var order = new List<int>();
        inbox.Enqueue(() => order.Add(0));
        await Assert.That(posts).IsEmpty();
        inbox.Attach(1);
        inbox.RetryPost();
        inbox.RetryPost();
        for (var index = 1; index < Batch; index++)
        {
            var item = index;
            inbox.Enqueue(() =>
            {
                order.Add(item);
                if (item == Batch - 1)
                {
                    inbox.Enqueue(() => order.Add(Batch));
                }
            });
        }

        await Assert.That(posts.Count).IsEqualTo(ExpectedPosts - 1);
        inbox.Drain();
        await Assert.That(order.Count).IsEqualTo(Batch);
        await Assert.That(posts.Count).IsEqualTo(ExpectedPosts);
        inbox.Drain();
        await Assert.That(order.Count).IsEqualTo(Batch + 1);
        for (var index = 0; index < order.Count; index++)
        {
            await Assert.That(order[index]).IsEqualTo(index);
        }

        await Assert.That(posts.Count).IsEqualTo(ExpectedPosts);
    }

    /// <summary>A failed callback cannot consume the wakeup for the remaining work.</summary>
    /// <returns>Failure and continuation assertions.</returns>
    [Test]
    public async Task ThrowingCallback()
    {
        var posts = 0;
        var inbox = new WorkerInbox(_ => Interlocked.Increment(ref posts) > 0);
        inbox.Attach(1);
        var delivered = false;
        inbox.Enqueue(static () => throw new InvalidOperationException());
        inbox.Enqueue(() => delivered = true);
        await Assert.That(() => inbox.Drain()).Throws<InvalidOperationException>();
        await Assert.That(delivered).IsFalse();
        const int Expected = 2;
        await Assert.That(posts).IsEqualTo(Expected);
        inbox.Drain();
        await Assert.That(delivered).IsTrue();
    }

    /// <summary>Checks single delivery with concurrent workers and one notification per batch.</summary>
    /// <returns>Batch assertions.</returns>
    [Test]
    public async Task ConcurrentBurst()
    {
        const int Count = 1024;
        var posts = 0;
        var inbox = new WorkerInbox(_ => Interlocked.Increment(ref posts) > 0);
        inbox.Attach(1);
        var seen = new int[Count];
        _ = Parallel.For(0, Count, index => inbox.Enqueue(() => seen[index]++));
        await Assert.That(posts).IsEqualTo(1);
        for (var index = 0; index < Count; index += Batch)
        {
            inbox.Drain();
        }

        await Assert.That(posts).IsEqualTo(Count / Batch);
        await Assert.That(Array.TrueForAll(seen, static count => count == 1)).IsTrue();
    }
}
