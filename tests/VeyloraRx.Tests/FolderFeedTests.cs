// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Exercises folder views and the background feed with isolated directories.</summary>
public sealed partial class FolderFeedTests
{
    /// <summary>Maximum time for background operations.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Checks filtered rows, details, cache collisions and truncated snapshots.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ViewFormatsAndFiltersRows()
    {
        using var folder = new TestFolder();
        const int ExtraFiles = 34;
        const int TotalFiles = 38;
        const int CacheCapacity = 32;
        _ = Directory.CreateDirectory(Path.Join(folder.Path, "Directory"));
        await File.WriteAllBytesAsync(Path.Join(folder.Path, "small.txt"), new byte[12]);
        await File.WriteAllBytesAsync(Path.Join(folder.Path, "medium.txt"), new byte[1536]);
        await File.WriteAllBytesAsync(Path.Join(folder.Path, "large.txt"), new byte[1_048_576]);
        for (var index = 0; index < ExtraFiles; index++)
        {
            await File.WriteAllTextAsync(Path.Join(folder.Path, $"extra{index:D2}.txt"), string.Empty);
        }

        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, FolderSnapshot.DefaultLimit, CancellationToken.None);
        var view = new FolderView(snapshot, string.Empty, CancellationToken.None);
        await Assert.That(view.Directory).IsEqualTo(folder.Path);
        await Assert.That(view.Cue).IsEqualTo(folder.Path);
        await Assert.That(view.Count).IsEqualTo(TotalFiles);
        await Assert.That(view.Row(0).Verb).IsEqualTo("browse");
        await Assert.That(view.Row(0).Metadata!.StartsWith("Folder   ·   ", StringComparison.Ordinal)).IsTrue();
        var first = view.Row(0);
        await Assert.That(Desktop.IconPath(first)).IsEqualTo(first.Target);
        await Assert.That(view.Row(0, true).Metadata).IsNull();
        await Assert.That(view.Row(0)).IsEqualTo(first);
        _ = view.Row(CacheCapacity);
        await Assert.That(view.Row(0)).IsEqualTo(first);
        foreach (var pair in new[] { ("small", "12 B"), ("medium", "1.5 KiB"), ("large", "1 MiB") })
        {
            var filtered = new FolderView(snapshot, pair.Item1.ToUpperInvariant(), CancellationToken.None);
            var compact = filtered.Row(0, true);
            await Assert.That(compact.Metadata).IsNull();
            await Assert.That(Desktop.IconPath(compact)).IsEqualTo(compact.Target);
            await Assert.That(filtered.Count).IsEqualTo(1);
            await Assert.That(filtered.Row(0).Verb).IsEqualTo("file");
            await Assert.That(filtered.Row(0).Target).IsEqualTo(Path.Join(folder.Path, $"{pair.Item1}.txt"));
            await Assert.That(filtered.Row(0).Metadata!.StartsWith($"{pair.Item2}   ·   ", StringComparison.Ordinal)).IsTrue();
        }

        var partial = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, 1, CancellationToken.None);
        await Assert.That(new FolderView(partial, string.Empty, CancellationToken.None).Cue).IsEqualTo($"Partial list   ·   {folder.Path}");
        await Assert.That(() => new FolderView(snapshot, "x", new CancellationToken(true))).Throws<OperationCanceledException>();
        var menu = new FolderView("Choose", new Tile("item", "browse", "target"));
        await Assert.That(menu.Directory).IsEqualTo(string.Empty);
        await Assert.That(menu.Row(0).Target).IsEqualTo("target");
    }

    /// <summary>Checks drive filtering, snapshot reuse, invalidation and watcher ownership.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RequestsReuseSnapshotsAndReplaceWatchers()
    {
        const int Two = 2;
        const int Three = 3;
        using var first = new TestFolder();
        using var second = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(first.Path, "alpha.txt"), "a");
        await File.WriteAllTextAsync(Path.Join(first.Path, "beta.txt"), "b");
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var watches = new List<TestWatch>();
        var reads = 0;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Roots = static () => ["C:\\", "D:\\"],
            Watch = (_, invalidate) =>
            {
                var watch = new TestWatch(invalidate);
                watches.Add(watch);
                return watch;
            },
            Read = (path, order, hidden, limit, token) =>
            {
                reads++;
                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            await CheckDrives(feed, results);
            var revision = feed.Request(first.Path, FolderOrder.Name, false, string.Empty, false);
            var initial = await Next(results);
            await Assert.That(initial.Revision).IsEqualTo(revision);
            await Assert.That(initial.View.Count).IsEqualTo(Two);
            _ = feed.Request(first.Path, FolderOrder.Name, false, "ALPHA", false);
            var filtered = await Next(results);
            await Assert.That(filtered.View.Count).IsEqualTo(1);
            await Assert.That(reads).IsEqualTo(1);
            watches[0].Invalidate();
            var refreshed = await Next(results);
            await Assert.That(refreshed.View.Count).IsEqualTo(1);
            await Assert.That(reads).IsEqualTo(Two);
            _ = feed.Request(first.Path, FolderOrder.Size, true, string.Empty, true);
            _ = await Next(results);
            await Assert.That(reads).IsEqualTo(Three);
            _ = feed.Request(second.Path, FolderOrder.Name, false, string.Empty, false);
            _ = await Next(results);
            await Assert.That(watches[0].Disposed).IsTrue();
            await Assert.That(watches.Count).IsEqualTo(Two);
            _ = feed.Request(string.Empty, FolderOrder.Name, false, string.Empty, false);
            _ = await Next(results);
            await Assert.That(watches[1].Disposed).IsTrue();
        }
        finally
        {
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }
    }

    /// <summary>Checks cancellation discards obsolete scans and pending requests coalesce.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task NewRequestCancelsOldScan()
    {
        const int ExpectedCalls = 2;
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "new.txt"), string.Empty);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var calls = 0;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = static (_, _) => new TestWatch(static () => { }),
            Read = (path, order, hidden, limit, token) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    started.SetResult();
                    _ = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(TimeoutSeconds));
                    token.ThrowIfCancellationRequested();
                }

                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            _ = feed.Request(folder.Path, FolderOrder.Name, false, "old", false);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            var revision = feed.Request(folder.Path, FolderOrder.Name, false, "new", true);
            var result = await Next(results);
            await Assert.That(result.Revision).IsEqualTo(revision);
            await Assert.That(result.View.Row(0).Title).IsEqualTo("new.txt");
            await Assert.That(calls).IsEqualTo(ExpectedCalls);
        }
        finally
        {
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }
    }

    /// <summary>Checks unavailable folders and unsupported watchers leave the worker usable.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExpectedErrorsProduceFallback()
    {
        using var folder = new TestFolder();
        foreach (var error in new Exception[] { new IOException(), new UnauthorizedAccessException(), new ArgumentException() })
        {
            var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
            var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view))) { Watch = (_, _) => throw error, Read = (_, _, _, _, _) => throw error };
            var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
            try
            {
                var revision = feed.Request(folder.Path, FolderOrder.Name, false, string.Empty, false);
                var result = await Next(results);
                await Assert.That(result.Revision).IsEqualTo(revision);
                await Assert.That(result.View.Cue).IsEqualTo("Folder unavailable");
                await Assert.That(result.View.Row(0).Title).IsEqualTo("Return to drives");
            }
            finally
            {
                feed.Stop();
                await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            }
        }
    }

    /// <summary>Checks a real filesystem watcher invalidates after a directory change.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ObserveNotifiesForChanges()
    {
        using var folder = new TestFolder();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = FolderFeed.Observe(folder.Path, () => changed.TrySetResult());
        await File.WriteAllTextAsync(Path.Join(folder.Path, "created.txt"), "content");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(changed.Task.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Checks each watcher callback and disposal when event activation fails.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SubscribeHandlesNotificationsAndActivationFailure()
    {
        using var folder = new TestFolder();
        using var watcher = new TestFileWatcher(folder.Path);
        var notifications = 0;
        using var subscription = FolderFeed.Subscribe(watcher, () => notifications++);
        watcher.RaiseEvents();
        const int ExpectedNotifications = 5;
        await Assert.That(notifications).IsEqualTo(ExpectedNotifications);
        var invalid = new FileSystemWatcher();
        await Assert.That(() => FolderFeed.Subscribe(invalid, static () => { })).Throws<FileNotFoundException>();
    }

    /// <summary>Checks cancellation stops an idle worker.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task LifetimeCancellationStopsWorker()
    {
        using var cancellation = new CancellationTokenSource();
        var feed = new FolderFeed(static (_, _) => { });
        var worker = feed.RunAsync(cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await worker).Throws<OperationCanceledException>();
    }

    /// <summary>Reads one publication within a bounded interval.</summary>
    /// <param name="channel">Publication queue.</param>
    /// <returns>The next publication.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<(long Revision, FolderView View)> Next(Channel<(long Revision, FolderView View)> channel) =>
        channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Checks case-insensitive drive filtering.</summary>
    /// <param name="feed">Feed being exercised.</param>
    /// <param name="results">Publication queue.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckDrives(FolderFeed feed, Channel<(long Revision, FolderView View)> results)
    {
        var revision = feed.Request(string.Empty, FolderOrder.Name, false, "d:", false);
        var drives = await Next(results);
        await Assert.That(drives.Revision).IsEqualTo(revision);
        await Assert.That(drives.View.Count).IsEqualTo(1);
        await Assert.That(drives.View.Row(0).Title).IsEqualTo("D:\\");
    }

    /// <summary>Owns one temporary directory.</summary>
    private sealed class TestFolder : IDisposable
    {
        /// <summary>Initializes a new instance of the <see cref="TestFolder"/> class.</summary>
        internal TestFolder()
        {
            Path = System.IO.Path.Join(System.IO.Path.GetTempPath(), $"VeyloraRx-{Guid.NewGuid():N}");
            _ = Directory.CreateDirectory(Path);
        }

        /// <summary>Gets the temporary path.</summary>
        internal string Path { get; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);
    }

    /// <summary>Records watcher disposal and exposes its invalidation callback.</summary>
    /// <param name="invalidate">The notification callback.</param>
    private sealed class TestWatch(Action invalidate) : IDisposable
    {
        /// <summary>Gets a value indicating whether this subscription was disposed.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        public void Dispose() => Disposed = true;

        /// <summary>Invokes the subscribed change callback.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Invalidate() => invalidate();
    }

    /// <summary>Raises native watcher callbacks without relying on event timing.</summary>
    /// <param name="path">Directory to observe.</param>
    private sealed class TestFileWatcher(string path) : FileSystemWatcher(path)
    {
        /// <summary>Raises each callback once.</summary>
        internal void RaiseEvents()
        {
            const string Entry = "entry";
            OnCreated(new(WatcherChangeTypes.Created, Path, Entry));
            OnDeleted(new(WatcherChangeTypes.Deleted, Path, Entry));
            OnChanged(new(WatcherChangeTypes.Changed, Path, Entry));
            OnRenamed(new(WatcherChangeTypes.Renamed, Path, Entry, "old"));
            OnError(new(new IOException()));
        }
    }
}
