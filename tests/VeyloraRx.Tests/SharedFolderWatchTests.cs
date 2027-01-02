// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;
using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Exercises shared directory subscriptions with independent file workers.</summary>
public sealed partial class FolderFeedTests
{
    /// <summary>Runs two live views through one Windows notification stream and closes them separately.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SharedWatchSurvivesClosingOneList()
    {
        using var folder = new TestFolder();
        var starts = 0;
        var hub = new FolderWatchHub((path, changed, failed) =>
        {
            _ = Interlocked.Increment(ref starts);
            return FolderFeed.Observe(path, changed, failed);
        });
        var first = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var second = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var left = new FolderFeed((id, view) => first.Writer.TryWrite((id, view))) { Watch = hub.Subscribe };
        var right = new FolderFeed((id, view) => second.Writer.TryWrite((id, view))) { Watch = hub.Subscribe };
        var leftWorker = Task.Run(() => left.RunAsync(CancellationToken.None));
        var rightWorker = Task.Run(() => right.RunAsync(CancellationToken.None));
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        try
        {
            _ = left.Request(folder.Path, FolderOrder.Name, false, string.Empty, false);
            _ = right.Request(folder.Path, FolderOrder.Size, true, "report", false);
            await Assert.That((await Next(first)).View.Count).IsZero();
            await Assert.That((await Next(second)).View.Count).IsZero();
            await Assert.That(Volatile.Read(ref starts)).IsEqualTo(1);
            await File.WriteAllTextAsync(Path.Join(folder.Path, "report.txt"), "first");
            await AwaitVisibleCount(first, 1);
            await AwaitVisibleCount(second, 1);
            left.Stop();
            await leftWorker.WaitAsync(timeout);
            await File.WriteAllTextAsync(Path.Join(folder.Path, "report-two.txt"), "second");
            const int Both = 2;
            await AwaitVisibleCount(second, Both);
            await Assert.That(Volatile.Read(ref starts)).IsEqualTo(1);
        }
        finally
        {
            left.Stop();
            right.Stop();
            await Task.WhenAll(leftWorker, rightWorker).WaitAsync(timeout);
        }
    }

    /// <summary>Checks that a failed stream interrupts the stale scan before any results are published.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WatchFailureInterruptsRead()
    {
        using var folder = new TestFolder();
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var starts = 0;
        Action? fail = null;
        var interrupted = false;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = (_, changed, failed) =>
            {
                starts++;
                fail = failed;
                return new TestWatch(changed);
            },
            Read = (path, order, hidden, limit, token) =>
            {
                if (starts == 1)
                {
                    fail!();
                    interrupted = token.IsCancellationRequested;
                }

                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            var revision = feed.Request(folder.Path, FolderOrder.Name, false, string.Empty, false);
            var ready = await Next(results);
            const int Reopened = 2;
            await Assert.That(ready.Revision).IsEqualTo(revision);
            await Assert.That(interrupted).IsTrue();
            await Assert.That(starts).IsEqualTo(Reopened);
            await Assert.That(ready.View.Directory).IsEqualTo(folder.Path);
        }
        finally
        {
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }
    }

    /// <summary>Waits through extra native notifications until the requested row count appears.</summary>
    /// <param name="queue">Worker publications.</param>
    /// <param name="count">Expected visible rows.</param>
    /// <returns>The wait for the desired snapshot.</returns>
    private static async Task AwaitVisibleCount(Channel<(long Revision, FolderView View)> queue, int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        while ((await queue.Reader.ReadAsync(timeout.Token)).View.Count != count)
        {
            timeout.Token.ThrowIfCancellationRequested();
        }
    }
}
