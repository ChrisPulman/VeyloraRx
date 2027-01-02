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

    /// <summary>Checks that filtering preserves the reversed file and directory groups for every view action.</summary>
    /// <returns>Projection assertions.</returns>
    [Test]
    public async Task ReverseFilteredRows()
    {
        const string FirstHit = "a-hit";
        const int FileIndex = 2;
        const int LastIndex = 3;
        using var folder = new TestFolder();
        foreach (var name in new[] { FirstHit, "b-miss", "c-hit", "d-miss" })
        {
            _ = Directory.CreateDirectory(Path.Join(folder.Path, name));
            await File.WriteAllTextAsync(Path.Join(folder.Path, $"{name}.txt"), name);
        }

        var token = CancellationToken.None;
        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, token);
        var reversed = snapshot.Reorder(FolderOrder.Name, true, token);
        var view = new FolderView(reversed, "HIT", token);
        var top = Path.Join(folder.Path, "c-hit");
        await Assert.That(view.DropDirectory(0)).IsEqualTo(top);
        await Assert.That(view.Row(1).Title).IsEqualTo(FirstHit);
        await Assert.That(view.Row(FileIndex, true).Target).IsEqualTo($"{top}.txt");
        await Assert.That(view.Row(LastIndex).Title).IsEqualTo("a-hit.txt");
        await Assert.That(view.Columns(FileIndex).Size).IsEqualTo("5 B");
        await Assert.That(view.TransferPaths([0, FileIndex])[1]).IsEqualTo($"{top}.txt");
        await Assert.That(view.FolderPaths([0], 1)[0]).IsEqualTo(top);
        await Assert.That(snapshot[0].Name).IsEqualTo(FirstHit);
    }

    /// <summary>Alternates context menu lookups and tile paints without rebuilding paths or descriptions.</summary>
    /// <returns>Identity and allocation assertions for warmed rows.</returns>
    [Test]
    public async Task ReuseTileDetails()
    {
        const int Iterations = 1024;
        using var folder = new TestFolder();
        var path = Path.Join(folder.Path, "sample.txt");
        await File.WriteAllTextAsync(path, "sample");
        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        var view = new FolderView(snapshot, string.Empty, CancellationToken.None);
        var initial = view.Row(0, true);
        var detailed = view.Row(0);
        await Assert.That(initial.Target).IsEqualTo(path);
        await Assert.That(initial.Metadata).IsNull();
        await Assert.That(detailed.Metadata).IsNotNull();

        var reused = true;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Iterations; index++)
        {
            var compact = view.Row(0, true);
            var tile = view.Row(0);
            reused &= compact.Metadata is null && ReferenceEquals(initial.Target, compact.Target)
                && ReferenceEquals(initial.Target, tile.Target) && ReferenceEquals(detailed.Metadata, tile.Metadata);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(reused).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Checks extensionless files, mixed case, dotted folders and invalid source rows.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MatchVisibleType()
    {
        const int Pair = 2;
        const int ThirdFile = 4;
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(Path.Join(folder.Path, "dir.txt"));
        _ = Directory.CreateDirectory(Path.Join(folder.Path, "other"));
        foreach (var name in new[] { "a.log.txt", "b", "c.TXT", "d" })
        {
            await File.WriteAllTextAsync(Path.Join(folder.Path, name), name);
        }

        var token = CancellationToken.None;
        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, token);
        var view = new FolderView(snapshot, string.Empty, token);
        var rows = new int[view.Count];
        await Assert.That(view.CountVisibleFolders()).IsEqualTo(Pair);
        await Assert.That(new FolderView("Locations").CountVisibleFolders()).IsZero();
        var descending = snapshot.Reorder(FolderOrder.Name, true, token);
        await Assert.That(new FolderView(descending, ".txt", token).CountVisibleFolders()).IsEqualTo(1);
        await Assert.That(new FolderView(descending, "other", token).CountVisibleFolders()).IsEqualTo(1);
        await Assert.That(new FolderView(descending, "missing", token).CountVisibleFolders()).IsZero();
        await Assert.That(new FolderView("Locations").MatchingFiles(0, rows, Desktop.MarkType)).IsZero();
        await Assert.That(view.MatchingFiles(-1, rows, Desktop.MarkType)).IsZero();
        await Assert.That(view.MatchingFiles(0, rows, Desktop.MarkType)).IsEqualTo(Pair);
        await Assert.That(rows[1]).IsEqualTo(1);
        await Assert.That(view.MatchingFiles(Pair, rows, Desktop.MarkType)).IsEqualTo(Pair);
        await Assert.That(rows[1]).IsEqualTo(ThirdFile);
        await Assert.That(view.MatchingFiles(view.Count - 1, rows, Desktop.MarkType)).IsEqualTo(Pair);
        await Assert.That(rows[0]).IsEqualTo(ThirdFile - 1);
    }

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
            Watch = (_, invalidate, _) =>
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

    /// <summary>Filtering and sorting during a cold read use the same directory enumeration.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ColdReadServesLatestFilter()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "first.txt"), "abc");
        await File.WriteAllTextAsync(Path.Join(folder.Path, "last.txt"), "a");
        await File.WriteAllTextAsync(Path.Join(folder.Path, "other.bin"), "data");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var reads = 0;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = static (_, _, _) => new TestWatch(static () => { }),
            Read = (path, order, hidden, limit, token) =>
            {
                _ = Interlocked.Increment(ref reads);
                _ = started.TrySetResult();
                _ = resume.Wait(TimeSpan.FromSeconds(TimeoutSeconds), token);
                return FolderSnapshot.Read(path, order, hidden, limit, token);
            },
        };
        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            _ = feed.Request(folder.Path, FolderOrder.Name, false, string.Empty, true);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            _ = feed.Request(folder.Path, FolderOrder.Name, false, "first", false);
            var revision = feed.Request(folder.Path, FolderOrder.Size, false, ".TXT", false, true);
            resume.Set();
            var latest = await Next(results);
            await Assert.That(latest.Revision).IsEqualTo(revision);
            await Assert.That(latest.View.Row(0).Title).IsEqualTo("last.txt");
            await Assert.That(latest.View.Row(1).Title).IsEqualTo("first.txt");
            await Assert.That(reads).IsEqualTo(1);
        }
        finally
        {
            resume.Set();
            feed.Stop();
            await worker.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }
    }

    /// <summary>Checks cancellation discards obsolete scans and pending requests coalesce.</summary>
    /// <param name="transfer">Exercise a transfer refresh before and during the first scan.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NewRequestCancelsOldScan(bool transfer)
    {
        const int ExpectedCalls = 2;
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "new.txt"), string.Empty);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var results = Channel.CreateUnbounded<(long Revision, FolderView View)>();
        var calls = 0;
        var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view)))
        {
            Watch = static (_, _, _) => new TestWatch(static () => { }),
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
        _ = feed.Request(folder.Path, FolderOrder.Name, false, transfer ? "new" : "old", false);
        if (transfer)
        {
            _ = feed.RefreshAfterTransfer();
        }

        var worker = Task.Run(() => feed.RunAsync(CancellationToken.None));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            var revision = transfer ? feed.RefreshAfterTransfer() : feed.Request(folder.Path, FolderOrder.Name, false, "new", true);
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
            var feed = new FolderFeed((revision, view) => results.Writer.TryWrite((revision, view))) { Watch = (_, _, _) => throw error, Read = (_, _, _, _, _) => throw error };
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
        using var watcher = FolderFeed.Observe(folder.Path, () => changed.TrySetResult(), static () => { });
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
        var failures = 0;
        using var subscription = FolderFeed.Subscribe(watcher, () => notifications++, () => failures++);
        watcher.RaiseEvents();
        const int ExpectedNotifications = 4;
        await Assert.That(failures).IsEqualTo(1);
        await Assert.That(notifications).IsEqualTo(ExpectedNotifications);
        var invalid = new FileSystemWatcher();
        await Assert.That(() => FolderFeed.Subscribe(invalid, static () => { }, static () => { })).Throws<FileNotFoundException>();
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
