// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Threading.Channels;
using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Exercises recovery when a directory subscription fails.</summary>
public sealed partial class FolderFeedTests
{
    /// <summary>Refreshes through the current watch and replaces a failed watch before scanning again.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailedWatchIsReplacedBeforeReading()
    {
        const int ExpectedReads = 3;
        const int ExpectedWatches = 2;
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "first.txt"), "first");
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var events = new ConcurrentQueue<string>();
        var watches = new List<RecoveryWatch>();
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = (_, changed, failed) =>
            {
                var number = watches.Count + 1;
                events.Enqueue($"watch{number}");
                var watch = new RecoveryWatch(number, changed, failed, events);
                watches.Add(watch);
                return watch;
            },
            Read = (path, order, hidden, limit, token) =>
            {
                events.Enqueue("read");
                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            var revision = feed.Request(folder.Path, FolderOrder.Name, false, string.Empty, false);
            var initial = await Next(results);
            await Assert.That(initial.Revision).IsEqualTo(revision);
            await Assert.That(initial.View.Count).IsEqualTo(1);
            await File.WriteAllTextAsync(Path.Join(folder.Path, "second.txt"), "second");
            watches[0].Change();
            var changed = await Next(results);
            await Assert.That(changed.Revision).IsEqualTo(revision);
            await Assert.That(changed.View.Count).IsEqualTo(ExpectedWatches);
            await Assert.That(watches.Count).IsEqualTo(1);
            await File.WriteAllTextAsync(Path.Join(folder.Path, "third.txt"), "third");
            watches[0].Fail();
            var recovered = await Next(results);
            await Assert.That(recovered.Revision).IsEqualTo(revision);
            await Assert.That(recovered.View.Count).IsEqualTo(ExpectedReads);
            await Assert.That(watches.Count).IsEqualTo(ExpectedWatches);
            await Assert.That(watches[0].Disposed).IsTrue();
            await Assert.That(watches[1].Disposed).IsFalse();
            await Assert.That(string.Join(',', events)).IsEqualTo("watch1,read,read,dispose1,watch2,read");
        }
        finally
        {
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }

        await Assert.That(watches[1].Disposed).IsTrue();
    }

    /// <summary>Retries a failed subscription on a later request before reusing folder metadata.</summary>
    /// <param name="native">Whether the failing registration reports a native error.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MissingWatchIsRetriedOnSameFolderRequest(bool native)
    {
        const int ExpectedCalls = 2;
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "first.txt"), "first");
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var events = new ConcurrentQueue<string>();
        var attempts = 0;
        RecoveryWatch? watch = null;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = (_, changed, failed) =>
            {
                attempts++;
                events.Enqueue($"watch{attempts}");
                if (attempts == 1)
                {
                    if (native)
                    {
                        throw new System.ComponentModel.Win32Exception();
                    }

                    throw new IOException("The test watcher could not start.");
                }

                watch = new(attempts, changed, failed, events);
                return watch;
            },
            Read = (path, order, hidden, limit, token) =>
            {
                events.Enqueue("read");
                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            var revision = feed.Request(folder.Path, FolderOrder.Name, false, string.Empty, false);
            var initial = await Next(results);
            await Assert.That(initial.Revision).IsEqualTo(revision);
            await Assert.That(initial.View.Count).IsEqualTo(1);
            await File.WriteAllTextAsync(Path.Join(folder.Path, "new.txt"), "new");
            var nextRevision = feed.Request(folder.Path, FolderOrder.Name, false, "new", false);
            var refreshed = await Next(results);
            await Assert.That(refreshed.Revision).IsEqualTo(nextRevision);
            await Assert.That(refreshed.View.Count).IsEqualTo(1);
            await Assert.That(refreshed.View.Row(0).Title).IsEqualTo("new.txt");
            await Assert.That(attempts).IsEqualTo(ExpectedCalls);
            await Assert.That(string.Join(',', events)).IsEqualTo("watch1,read,watch2,read");
        }
        finally
        {
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }

        await Assert.That(watch!.Disposed).IsTrue();
    }

    /// <summary>Records a watch lifetime and exposes synthetic filesystem notifications.</summary>
    /// <param name="number">Subscription sequence number.</param>
    /// <param name="changed">Normal change callback.</param>
    /// <param name="failed">Failure callback.</param>
    /// <param name="events">Observed lifecycle operations.</param>
    private sealed class RecoveryWatch(int number, Action changed, Action failed, ConcurrentQueue<string> events) : IDisposable
    {
        /// <summary>Gets whether this subscription was disposed.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Disposed = true;
            events.Enqueue($"dispose{number}");
        }

        /// <summary>Raises an ordinary notification.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Change() => changed();

        /// <summary>Raises a watcher failure.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Fail() => failed();
    }
}
