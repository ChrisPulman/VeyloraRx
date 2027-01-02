// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks the bounded handoff from a folder worker to a busy UI.</summary>
public sealed class FolderDeliveryTests
{
    /// <summary>Bursts replace both generation and view, including repeated updates in one generation.</summary>
    /// <returns>Queue size, allocation and identity checks.</returns>
    [Test]
    public async Task CoalesceBursts()
    {
        const int Changes = 4096;
        var queue = new Queue<Action>();
        var received = new List<(long Revision, FolderView View)>();
        var delivery = new FolderDelivery(queue.Enqueue, (revision, view) => received.Add((revision, view)));
        var first = new FolderView("first");
        var latest = new FolderView("latest");
        delivery.Post(0, first);
        delivery.Post(1, first);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 1; index <= Changes; index++)
        {
            delivery.Post(index, first);
            delivery.Post(index, latest);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(queue.Count).IsEqualTo(1);
        var callback = queue.Dequeue();
        callback();
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0]).IsEqualTo(((long)Changes, latest));
        delivery.Post(Changes, first);
        await Assert.That(ReferenceEquals(queue.Peek(), callback)).IsTrue();
        queue.Dequeue()();
        await Assert.That(received[1]).IsEqualTo(((long)Changes, first));
    }

    /// <summary>Closing one feed invalidates queued and late work independently of its peer.</summary>
    /// <returns>Publication checks after worker shutdown.</returns>
    [Test]
    public async Task RetireWithPendingWork()
    {
        var queue = new Queue<Action>();
        var received = new List<long>();
        var retired = new FolderDelivery(queue.Enqueue, (revision, _) => received.Add(revision));
        var live = new FolderDelivery(queue.Enqueue, (revision, _) => received.Add(revision));
        var feed = new FolderFeed(retired.Post) { Delivery = retired };
        var view = new FolderView("pending");
        retired.Post(0, view);
        live.Post(1, view);
        feed.Stop();
        retired.Post(0, view);
        while (queue.TryDequeue(out var callback))
        {
            callback();
        }

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0]).IsEqualTo(1L);
    }
}
