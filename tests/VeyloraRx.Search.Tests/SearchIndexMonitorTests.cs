// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies coalesced repairs and watcher recovery using isolated local roots.</summary>
public sealed class SearchIndexMonitorTests
{
    /// <summary>Application fixture name.</summary>
    private const string Editor = "Editor";

    /// <summary>Stops a blocked provider and lets its cancellation callback reenter watcher state.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsProviderWithoutHoldingWatcherLock()
    {
        const int TimeoutSeconds = 5;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var callback = new ManualResetEventSlim();
            FakeWatcher? watcher = null;
            using var monitor = new SearchIndexMonitor(
                new()
                {
                    ApplicationRoots = [],
                    FileRoots = [root.FullName],
                    InstalledApplications = token =>
                    {
                        using var registration = token.UnsafeRegister(
                            static state =>
                            {
                                var (source, completed) = ((FakeWatcher Source, ManualResetEventSlim Completed))state!;
                                source.Changed();
                                completed.Set();
                            },
                            (watcher!, callback));
                        started.SetResult();
                        _ = callback.Wait(timeout, CancellationToken.None);
                        token.ThrowIfCancellationRequested();
                        return [];
                    },
                },
                static () => { },
                (_, changed, failed) => watcher = new(changed, failed));
            var refresh = Task.Run(() => monitor.Refresh(CancellationToken.None));
            await started.Task.WaitAsync(timeout);
            watcher!.Changed();
            await Assert.That((await refresh.WaitAsync(timeout)).Count).IsEqualTo(0);
            await Assert.That(callback.IsSet).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Invalidation cancels an active provider before it returns, while the bounded retry can finish.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsProviderDuringEnumeration()
    {
        const int CompletedAttempts = 2;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            FakeWatcher? watcher = null;
            var scans = 0;
            var observedCancellation = false;
            var retryWasCanceled = true;
            using var monitor = new SearchIndexMonitor(
                new()
                {
                    ApplicationRoots = [],
                    FileRoots = [root.FullName],
                    InstalledApplications = token =>
                    {
                        scans++;
                        watcher!.Changed();
                        if (scans == 1)
                        {
                            observedCancellation = token.IsCancellationRequested;
                            token.ThrowIfCancellationRequested();
                        }

                        retryWasCanceled = token.IsCancellationRequested;
                        return [new(Editor, "editor.exe", SearchResultKind.Application)];
                    },
                },
                static () => { },
                (_, changed, failed) => watcher = new(changed, failed));
            await Assert.That(ReferenceEquals(monitor.Current, monitor.Refresh(CancellationToken.None))).IsTrue();
            await Assert.That(observedCancellation).IsTrue();
            await Assert.That(monitor.Refresh(CancellationToken.None).Search(Editor).Count).IsEqualTo(1);
            await Assert.That(retryWasCanceled).IsFalse();
            await Assert.That(scans).IsEqualTo(CompletedAttempts);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves independent discovery cancellation instead of treating it as supersession.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesProviderCancellation()
    {
        var fail = true;
        using var monitor = new SearchIndexMonitor(
            new() { ApplicationRoots = [], FileRoots = [], InstalledApplications = _ => fail ? throw new OperationCanceledException() : [] },
            static () => { });
        await Assert.That(() => monitor.Refresh(CancellationToken.None)).Throws<OperationCanceledException>();
        fail = false;
        await Assert.That(monitor.Refresh(CancellationToken.None).Count).IsEqualTo(0);
    }

    /// <summary>Abandons obsolete discovery without retrying synchronously during continuous churn.</summary>
    /// <param name="cancelCaller">Whether caller cancellation wins over supersession.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RetainsGenerationDuringChurn(bool cancelCaller)
    {
        const int ScansAfterChurn = 2;
        const int ScansAfterRetry = 3;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            FakeWatcher? watcher = null;
            var notifications = 0;
            var scans = 0;
            var churn = false;
            using var cancellation = new CancellationTokenSource();
            using var monitor = new SearchIndexMonitor(
                new()
                {
                    ApplicationRoots = [],
                    FileRoots = [root.FullName],
                    InstalledApplications = _ =>
                    {
                        scans++;
                        if (churn)
                        {
                            watcher!.Changed();
                            watcher.Changed();
                            if (cancelCaller)
                            {
                                cancellation.Cancel();
                            }
                        }

                        return [new("Imported", "imported", SearchResultKind.Application)];
                    },
                },
                () => notifications++,
                (_, changed, failed) => watcher = new(changed, failed));
            var initial = monitor.Refresh(CancellationToken.None);
            churn = true;
            if (cancelCaller)
            {
                await Assert.That(() => monitor.Repair(cancellation.Token)).Throws<OperationCanceledException>();
            }
            else
            {
                await Assert.That(ReferenceEquals(initial, monitor.Repair(cancellation.Token))).IsTrue();
            }

            await Assert.That(ReferenceEquals(initial, monitor.Current)).IsTrue();
            await Assert.That(scans).IsEqualTo(ScansAfterChurn);
            await Assert.That(notifications).IsEqualTo(1);
            churn = false;
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "Retried.txt"), string.Empty);
            await Assert.That(monitor.Refresh(CancellationToken.None).Search("Retried").Count).IsEqualTo(1);
            await Assert.That(scans).IsEqualTo(ScansAfterRetry);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>A continuously changing folder cannot indefinitely starve the first usable index.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PublishesUnderSustainedChanges()
    {
        const int TwoScans = 2;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            FakeWatcher? watcher = null;
            var signals = 0;
            IReadOnlyList<SearchResult> Discover(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                watcher!.Changed();
                return [new(Editor, "editor.exe", SearchResultKind.Application)];
            }

            using var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [], FileRoots = [root.FullName], InstalledApplications = Discover },
                () => signals++,
                (_, changed, failed) => watcher = new(changed, failed));
            await Assert.That(monitor.Refresh(CancellationToken.None).Count).IsEqualTo(0);
            var usable = monitor.Refresh(CancellationToken.None);
            await Assert.That(usable.Search(Editor).Count).IsEqualTo(1);
            await Assert.That(signals).IsEqualTo(TwoScans);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "Queued.txt"), string.Empty);
            var repaired = monitor.Refresh(CancellationToken.None);
            await Assert.That(repaired.Search("Queued").Count).IsEqualTo(1);
            await Assert.That(repaired.Search(Editor).Count).IsEqualTo(1);
            await Assert.That(usable.Count).IsEqualTo(1);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Stops cooperative inventory traversal at filesystem enumeration boundaries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task StopsObsoleteDiscovery()
    {
        var checks = 0;
        await Assert.That(() => SearchIndex.Build(
            new() { ApplicationRoots = [], FileRoots = [], AdditionalApplications = [new("App", "app", SearchResultKind.Application)] },
            () =>
            {
                checks++;
                return checks == 1;
            },
            CancellationToken.None)).Throws<OperationCanceledException>();
        await Assert.That(checks).IsEqualTo(1);
    }

    /// <summary>Repairs changed roots while retaining unrelated names and deleting stale targets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CoalescesChangesAndRepairsOnlyDirtyRoots()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "apps"));
            var files = Directory.CreateDirectory(Path.Combine(root.FullName, "files"));
            var app = Path.Combine(apps.FullName, "Editor.exe");
            var file = Path.Combine(files.FullName, "Old.txt");
            await File.WriteAllTextAsync(app, string.Empty);
            await File.WriteAllTextAsync(file, string.Empty);
            var watchers = new Dictionary<string, FakeWatcher>(StringComparer.OrdinalIgnoreCase);
            var notifications = 0;
            using var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [apps.FullName, apps.FullName, string.Empty], FileRoots = [files.FullName] },
                () => notifications++,
                (path, changed, failed) => watchers[path] = new(changed, failed));
            await Assert.That(monitor.Current.Count).IsEqualTo(0);
            var initial = monitor.Refresh(CancellationToken.None);
            await Assert.That(initial.Search(Editor)[0].Kind).IsEqualTo(SearchResultKind.Application);
            var fileWatcher = watchers[files.FullName + Path.DirectorySeparatorChar];
            File.Delete(file);
            await File.WriteAllTextAsync(Path.Combine(files.FullName, "New.txt"), string.Empty);
            fileWatcher.Changed();
            fileWatcher.Changed();
            await Assert.That(notifications).IsEqualTo(1);
            File.Delete(app);
            var repaired = monitor.Refresh(CancellationToken.None);
            await Assert.That(repaired.Search("Old").Count).IsEqualTo(0);
            await Assert.That(repaired.Search("New").Count).IsEqualTo(1);
            await Assert.That(repaired.Search(Editor).Count).IsEqualTo(1);
            await Assert.That(ReferenceEquals(repaired, monitor.Refresh(CancellationToken.None))).IsTrue();
            await Assert.That(monitor.Repair(CancellationToken.None).Search(Editor).Count).IsEqualTo(0);
            fileWatcher.Failed();
            fileWatcher.Failed();
            await Assert.That(fileWatcher.Disposed).IsTrue();
            _ = monitor.Refresh(CancellationToken.None);
            await Assert.That(ReferenceEquals(fileWatcher, watchers[files.FullName + Path.DirectorySeparatorChar])).IsFalse();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Ensures a pending retry on one root cannot swallow notifications for another.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatcherFailureDoesNotBlockOtherRoots()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var offline = root.CreateSubdirectory("offline");
            var online = root.CreateSubdirectory("online");
            FakeWatcher? watcher = null;
            var notifications = 0;
            using var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [], FileRoots = [offline.FullName, online.FullName] },
                () => notifications++,
                (path, changed, failed) => path.StartsWith(offline.FullName, StringComparison.OrdinalIgnoreCase)
                    ? throw new IOException()
                    : watcher = new(changed, failed));
            _ = monitor.Refresh(CancellationToken.None);
            await File.WriteAllTextAsync(Path.Combine(online.FullName, "Ready.txt"), string.Empty);
            watcher!.Changed();
            watcher.Changed();
            await Assert.That(notifications).IsEqualTo(1);
            await Assert.That(monitor.Refresh(CancellationToken.None).Search("Ready").Count).IsEqualTo(1);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Retries unavailable watcher creation and initially missing roots.</summary>
    /// <param name="denied">Whether watcher creation fails with access denial.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversWatcherStartup(bool denied)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var missing = Path.Combine(root.FullName, "missing");
            var attempts = 0;
            using var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [], FileRoots = [root.FullName, missing] },
                static () => { },
                (_, changed, failed) =>
                {
                    attempts++;
                    if (attempts == 1)
                    {
                        if (denied)
                        {
                            throw new UnauthorizedAccessException();
                        }

                        throw new IOException();
                    }

                    return new FakeWatcher(changed, failed);
                });
            _ = monitor.Refresh(CancellationToken.None);
            _ = monitor.Refresh(CancellationToken.None);
            _ = Directory.CreateDirectory(missing);
            await File.WriteAllTextAsync(Path.Combine(missing, "Available.txt"), string.Empty);
            await Assert.That(monitor.Repair(CancellationToken.None).Search("Available").Count).IsEqualTo(1);
            await Assert.That(attempts).IsGreaterThan(1);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves pending roots and the published generation after cancellation inside discovery.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RestoresCanceledWork()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var cancellation = new CancellationTokenSource();
            using var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [], FileRoots = [root.FullName] },
                static () => { },
                (_, changed, failed) =>
                {
                    cancellation.Cancel();
                    return new FakeWatcher(changed, failed);
                });
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "Retried.txt"), string.Empty);
            await Assert.That(() => monitor.Refresh(cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(monitor.Current.Count).IsEqualTo(0);
            await Assert.That(monitor.Refresh(CancellationToken.None).Search("Retried").Count).IsEqualTo(1);
            await Assert.That(() => monitor.Refresh(new(true))).Throws<OperationCanceledException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Checks native event routing and caller-owned watcher disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RoutesNativeWatcherEvents()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var changes = 0;
            var errors = 0;
            using var watcher = new IndexWatcher(root.FullName, () => changes++, () => errors++);
            watcher.OnChanged(watcher, new(WatcherChangeTypes.Created, root.FullName, "owned.txt"));
            watcher.OnError(watcher, new(new InternalBufferOverflowException()));
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(errors).IsEqualTo(1);
            using var monitor = new SearchIndexMonitor(new() { ApplicationRoots = [], FileRoots = [root.FullName] }, static () => { });
            _ = monitor.Refresh(CancellationToken.None);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Ignores late native callbacks after disposal and tolerates roots without watchers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IgnoresLateCallbacks()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            FakeWatcher? watcher = null;
            var notifications = 0;
            SearchIndexMonitor disposed;
            using (var monitor = new SearchIndexMonitor(
                new() { ApplicationRoots = [], FileRoots = [root.FullName, Path.Combine(root.FullName, "missing")] },
                () => notifications++,
                (_, changed, failed) => watcher = new(changed, failed)))
            {
                _ = monitor.Refresh(CancellationToken.None);
                disposed = monitor;
            }

            watcher!.Changed();
            await Assert.That(notifications).IsEqualTo(0);
            await Assert.That(() => disposed.Refresh(CancellationToken.None)).Throws<ObjectDisposedException>();
            await Assert.That(() => disposed.Repair(CancellationToken.None)).Throws<ObjectDisposedException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Bounds retained names by bytes and entries, including incremental replacements.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BoundsInventoryBytes()
    {
        var app = new SearchResult("App", "target", SearchResultKind.Application);
        var size = IndexBuilder.EstimateBytes(app);
        var options = new SearchIndexOptions { ApplicationRoots = [], FileRoots = [], AdditionalApplications = [app, app with { Target = "other" }], MaxInventoryBytes = size };
        await Assert.That(SearchIndex.Build(options).Count).IsEqualTo(1);
        using var monitor = new SearchIndexMonitor(options, static () => { });
        await Assert.That(monitor.Refresh(CancellationToken.None).Count).IsEqualTo(1);
        var builder = new IndexBuilder(new() { ApplicationRoots = [], FileRoots = [], MaxFiles = 1 }, new IndexFileSystem(), CancellationToken.None);
        builder.Retain(app);
        builder.Retain(app);
        await Assert.That(builder.Build().Length).IsEqualTo(1);
        await Assert.That(static () => SearchIndex.Build(new() { MaxInventoryBytes = 0 })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SearchIndexMonitor(null!, static () => { })).Throws<ArgumentNullException>();
        await Assert.That(static () => new SearchIndexMonitor(new(), null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SearchIndexMonitor(new() { MaxFiles = 0 }, static () => { })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SearchIndexMonitor(new() { MaxInventoryBytes = 0 }, static () => { })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SearchIndexMonitor(new() { MaxDepth = -1 }, static () => { })).Throws<ArgumentOutOfRangeException>();
    }
}
