// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Search;
using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Verifies connected drive search with isolated folders as stand-in volumes.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Label for an incomplete scan.</summary>
    private const string PartialLabel = "Partial";

    /// <summary>Label for a complete scan.</summary>
    private const string CompleteDriveLabel = "Drive index";

    /// <summary>Drive search result cap.</summary>
    private const int DriveLimit = 60;

    /// <summary>Search fragment.</summary>
    private const string DriveTerm = "report";

    /// <summary>First fixture entry.</summary>
    private const string ReportName = "report.txt";

    /// <summary>Number of connected synthetic volumes.</summary>
    private const int SharedVolumes = 2;

    /// <summary>Directory excluded from drive watcher callbacks.</summary>
    private const string DriveStateDirectory = "state";

    /// <summary>Shared persistent catalog filename.</summary>
    private const string SharedCacheName = "Files.dbrx";

    /// <summary>Checks extensionless files through both candidate prefilters.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ExtensionlessSearch()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var plain = Path.Join(root.Path, "README");
        var document = $"{plain}.txt";
        await File.WriteAllTextAsync(plain, "needle");
        await File.WriteAllTextAsync(document, "needle");
        var folder = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Serial = static _ => 1, Files = (_, _) => [plain, document] };
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        foreach (var query in new[] { "ext:", "ext:.", "name:read ext: path:README content:needle" })
        {
            var view = new FolderView(folder, query, token);
            await Assert.That(view.Count).IsEqualTo(1);
            await Assert.That(view.Row(0).Target).IsEqualTo(plain);
            var indexed = catalog.Search(query, [], static () => false, token);
            await Assert.That(indexed.Count).IsEqualTo(1);
            await Assert.That(indexed[0].Target).IsEqualTo(plain);
        }
    }

    /// <summary>Applies all predicates before limiting hits, including after ReactiveDB restoration.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IndexedFilePredicates()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        const string Query = "ext:txt size:>0 content:\"index phrase\"";
        var report = Path.Join(root.Path, ReportName);
        var other = Path.Join(root.Path, "blank.txt");
        await File.WriteAllTextAsync(report, "Find this INDEX PHRASE");
        File.SetAttributes(report, FileAttributes.Archive);
        await File.WriteAllTextAsync(other, string.Empty);
        _ = Directory.CreateDirectory(Path.Join(root.Path, "folder.txt"));
        var folder = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        const string AttributeFilter = "name:report attr:archive";
        await Assert.That(new FolderView(folder, "attr:invalid", token).Count).IsEqualTo(0);
        var matches = new FolderView(folder, AttributeFilter, token);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches.Row(0).Target).IsEqualTo(report);
        var view = new FolderView(folder, Query, token);
        await Assert.That(view.Count).IsEqualTo(1);
        await Assert.That(view.Row(0).Target).IsEqualTo(report);
        var paths = new List<string> { Path.Join(root.Path, "example.csv") };
        for (var index = 0; index <= DriveLimit; index++)
        {
            paths.Add(Path.Join(root.Path, $"note{index}.txt"));
        }

        paths.Add(report);
        paths.Add(report);
        const int MoreThanOnePage = 2050;
        while (paths.Count < MoreThanOnePage)
        {
            paths.Add(other);
        }

        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Serial = static _ => 1, Files = (_, _) => paths };
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        var counts = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => counts.Add(catalog.Search(Query, [], static () => false, token).Count), token);
        await Assert.That(counts[0]).IsEqualTo(1);
        var indexed = catalog.Search(AttributeFilter, [], static () => false, token);
        await Assert.That(indexed.Count).IsEqualTo(1);
        await Assert.That(indexed[0].Target).IsEqualTo(report);
        await Assert.That(catalog.Search(Query, [], static () => false, token)[0].Target).IsEqualTo(report);
        await Assert.That(catalog.Search("ext:txt", [], static () => false, token).Count).IsEqualTo(DriveLimit);
        await Assert.That(catalog.Search("name:absent-fragment", [], static () => false, token).Count).IsEqualTo(0);
        await Assert.That(catalog.Search(Query, [], static () => true, token).Count).IsEqualTo(0);
        var calls = 0;
        await Assert.That(catalog.Search(Query, [], () => Interlocked.Increment(ref calls) > 1, token).Count).IsEqualTo(0);
    }

    /// <summary>Checks progress past a blocked enumerator, deterministic ranking and cancellation.</summary>
    /// <param name="cancel">Whether the blocked generation is superseded.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BlockedDriveProgress(bool cancel)
    {
        using var root = new SessionRoot();
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = Path.Combine(root.Path, "slow");
        var fast = Path.Combine(root.Path, "fast");
        var third = Path.Combine(root.Path, "third");
        IEnumerable<string> Enumerate(string path, CancellationToken token)
        {
            if (path == slow)
            {
                started.Set();
                release.Wait(timeout.Token);
            }
            else
            {
                started.Wait(token);
            }

            return [Path.Combine(path, ReportName)];
        }

        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = Enumerate };
        var pass = catalog.RefreshAsync([slow, fast, third], false, Observe, lifetime.Token);
        try
        {
            await ready.Task.WaitAsync(timeout.Token);
            await Assert.That(pass.IsCompleted).IsFalse();
            await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(Path.Join(fast, ReportName));
            if (cancel)
            {
                await lifetime.CancelAsync();
            }
        }
        finally
        {
            release.Set();
        }

        if (cancel)
        {
            await Assert.That(() => pass).Throws<OperationCanceledException>();
            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
            return;
        }

        await pass;
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(Path.Join(slow, ReportName));

        void Observe()
        {
            if (DriveMatches(catalog).Count == SharedVolumes)
            {
                _ = ready.TrySetResult();
            }
        }
    }

    /// <summary>A reassignment between final publication and the serialized write leaves the prior record intact.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RevalidateDriveBeforeWrite()
    {
        using var root = new SessionRoot();
        var original = Path.Join(root.Path, ReportName);
        var next = Path.Join(root.Path, "other-report.txt");
        var current = original;
        var serial = 1U;
        var catalog = new DriveCatalog(root.Path) { Serial = _ => serial, Files = (_, _) => [current] };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        current = next;
        void SwapOnPublish()
        {
            var matches = DriveMatches(catalog);
            if (matches.Count != 0 && matches[0].Target == next)
            {
                serial = SharedVolumes;
            }
        }

        await catalog.RefreshAsync([root.Path], false, SwapOnPublish, CancellationToken.None);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        serial = 1;
        var seen = new List<string>();
        await catalog.RefreshAsync([root.Path], false, () => seen.Add(DriveMatches(catalog)[0].Target), CancellationToken.None);
        await Assert.That(seen[0]).IsEqualTo(original);
        await Assert.That(seen[^1]).IsEqualTo(next);
    }

    /// <summary>A smaller budget must not leave an obsolete tail visible to the next larger warm start.</summary>
    /// <param name="repair">Whether the smaller scan bypasses warm publication.</param>
    /// <param name="empty">Whether the current inventory contains no pages.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task ShrinkingDriveGeneration(bool repair, bool empty)
    {
        const int PageEntries = 2048;
        using var root = new SessionRoot();
        var prefix = empty ? Array.Empty<string>() : new string[PageEntries];
        for (var index = 0; index < prefix.Length; index++)
        {
            prefix[index] = Path.Join(root.Path, $"entry-{index}.txt");
        }

        var token = CancellationToken.None;
        string[] names = [.. prefix, Path.Join(root.Path, ReportName)];
        var full = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => names };
        await full.RefreshAsync([root.Path], false, static () => { }, token);
        await Assert.That(DriveMatches(full).Count).IsEqualTo(1);
        var budget = empty ? 1 : DrivePage.Create(prefix).Data.Length;
        var smaller = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => prefix, Budget = budget };
        await smaller.RefreshAsync([root.Path], false, static () => { }, token, repair);
        await Assert.That(smaller.Status).StartsWith(CompleteDriveLabel);
        names = prefix;
        var counts = new List<int>();
        await full.RefreshAsync([root.Path], false, () => counts.Add(DriveMatches(full).Count), token);
        await Assert.That(counts[0]).IsEqualTo(0);
        await Assert.That(counts[^1]).IsEqualTo(0);
    }

    /// <summary>Checks cold publication, persisted warm startup and replacement.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task WarmDriveCache()
    {
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Combine(root.Path, "data")).FullName;
        var report = Path.Combine(volume, ReportName);
        var next = Path.Combine(volume, "next-report.txt");
        await File.WriteAllTextAsync(report, string.Empty);
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1 };
        var updates = new List<int>();
        void Observe() => updates.Add(DriveMatches(catalog).Count);

        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(0);
        await Assert.That(updates[^1]).IsEqualTo(1);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(report);
        updates.Clear();
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(1);
        File.Move(report, next);
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(next);
        var limited = new DriveCatalog(root.Path) { Serial = static _ => 1, Budget = 1 };
        await limited.RefreshAsync([volume], false, static () => { }, CancellationToken.None);
        await Assert.That(limited.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(limited).Count).IsEqualTo(0);
        var file = Directory.GetFiles(root.Path, "*.dbrx")[0];
        await File.WriteAllBytesAsync(file, "bad"u8.ToArray());
        updates.Clear();
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(0);
        await Assert.That(catalog.Status).StartsWith(CompleteDriveLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(next);
        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("bad");
        updates.Clear();
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(1);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(next);
    }

    /// <summary>Shares one database while isolating replacement volumes at the same root.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCache()
    {
        using var root = new SessionRoot();
        var first = Path.Combine(root.Path, "first");
        var second = Path.Combine(root.Path, "second");
        var serial = 1U;
        var catalog = new DriveCatalog(root.Path) { Serial = _ => serial, Files = static (path, _) => [Path.Combine(path, ReportName)] };
        var counts = new List<int>();
        void Observe() => counts.Add(DriveMatches(catalog).Count);

        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        var databases = Directory.GetFiles(root.Path, "*.dbrx");
        await Assert.That(databases.Length).IsEqualTo(1);
        await Assert.That(databases[0]).IsEqualTo(Path.Combine(root.Path, SharedCacheName));
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(SharedVolumes);
        serial = SharedVolumes;
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(0);
        serial = 1;
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(SharedVolumes);
    }

    /// <summary>Isolates a damaged page and replaces its volume after a successful fresh scan.</summary>
    /// <param name="empty">Whether the damaged volume has no files.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RepairsOneDamagedVolume(bool empty)
    {
        using var root = new SessionRoot();
        var first = Path.Combine(root.Path, "damaged");
        var second = Path.Combine(root.Path, "healthy");
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (path, _) => empty && path == first ? [] : [Path.Combine(path, ReportName)] };
        var token = CancellationToken.None;
        await catalog.RefreshAsync([first, second], false, static () => { }, token);
        await using (var cache = await DriveCache.OpenAsync(Path.Combine(root.Path, SharedCacheName), token))
        {
            await cache.ReplaceAsync(Path.Combine(first, "00000001"), [[0]], token);
        }

        var counts = new List<int>();
        void Observe() => counts.Add(DriveMatches(catalog).Count);

        await catalog.RefreshAsync([first, second], false, Observe, token);
        await Assert.That(counts[0]).IsEqualTo(1);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, token);
        await Assert.That(counts[0]).IsEqualTo(empty ? 1 : SharedVolumes);
        await Assert.That(catalog.Status).StartsWith(CompleteDriveLabel);
    }

    /// <summary>Confirms a changed middle page is persisted between two unchanged pages.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task WarmDrivePageReplacement()
    {
        const int PageEntries = 2048;
        const string Marker = "REPORT.txt";
        using var root = new SessionRoot();
        var names = new string[PageEntries + PageEntries + 1];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = Path.Combine(root.Path, $"item-{i}.txt");
        }

        names[PageEntries] = Path.Combine(root.Path, ReportName);
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => names };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        var renamed = Path.Combine(root.Path, Marker);
        names[PageEntries] = renamed;
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(renamed);
        var snapshots = new List<string>();
        await catalog.RefreshAsync([root.Path], false, () => snapshots.Add(DriveMatches(catalog)[0].Target), CancellationToken.None);
        await Assert.That(snapshots[0]).IsEqualTo(renamed);
    }

    /// <summary>Detects reassignment on restore and during cold and warm scans without poisoning the cache.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ReassignedVolume()
    {
        using var root = new SessionRoot();
        var original = Path.Combine(root.Path, ReportName);
        var replacement = Path.Combine(root.Path, "replacement-report.txt");
        var serial = 1U;
        var swap = false;
        IEnumerable<string> Enumerate(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (swap)
            {
                serial = SharedVolumes;
                return [Path.Combine(path, Path.GetFileName(replacement))];
            }

            return [original];
        }

        var catalog = new DriveCatalog(root.Path) { Serial = _ => serial, Files = Enumerate };
        var published = new List<string>();
        void Observe()
        {
            foreach (var item in DriveMatches(catalog))
            {
                published.Add(item.Target);
            }
        }

        await catalog.RefreshAsync([root.Path], false, Observe, CancellationToken.None);
        swap = true;
        await catalog.RefreshAsync([root.Path], false, Observe, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
        serial = 1;
        var cold = Path.Combine(root.Path, "cold");
        await catalog.RefreshAsync([cold], false, Observe, CancellationToken.None);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
        await Assert.That(published).DoesNotContain(replacement);
        await Assert.That(published).DoesNotContain(Path.Combine(cold, Path.GetFileName(replacement)));
        var calls = 0;
        var changed = new DriveCatalog(root.Path) { Serial = _ => Interlocked.Increment(ref calls) == 1 ? 1U : 0U, Files = static (_, _) => [] };
        var counts = new List<int>();
        await changed.RefreshAsync([root.Path], false, () => counts.Add(DriveMatches(changed).Count), CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(0);
        serial = 1;
        swap = false;
        published.Clear();
        await catalog.RefreshAsync([root.Path], false, Observe, CancellationToken.None);
        await Assert.That(published[0]).IsEqualTo(original);
        await Assert.That(DriveCatalog.ReadSerial(Path.Combine(root.Path, "missing"))).IsEqualTo(0U);
    }

    /// <summary>After lost notifications only freshly enumerated paths may reach ranking, even on warm startup.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RepairSkipsStaleCache()
    {
        using var root = new SessionRoot();
        var cache = Directory.CreateDirectory(Path.Combine(root.Path, DriveStateDirectory)).FullName;
        var old = Path.Combine(root.Path, ReportName);
        var current = Path.Combine(root.Path, "current-report.txt");
        var file = old;
        var catalog = new DriveCatalog(cache) { Roots = () => [root.Path], Serial = static _ => 1, Files = (_, _) => [file] };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        file = current;
        var published = new List<string>();
        void Observe()
        {
            foreach (var match in DriveMatches(catalog))
            {
                published.Add(match.Target);
            }
        }

        catalog.Request();
        catalog.Repair();
        catalog.Stop();
        await catalog.RunAsync(Observe, CancellationToken.None);
        await Assert.That(published).DoesNotContain(old);
        await Assert.That(published).Contains(current);
        published.Clear();
        file = old;
        await catalog.RefreshAsync([root.Path], false, Observe, CancellationToken.None);
        await Assert.That(published[0]).IsEqualTo(current);
    }

    /// <summary>A memory-only volume stays searchable alongside a persistent one.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task MixedVolumeIdentities()
    {
        using var root = new SessionRoot();
        var transient = Path.Combine(root.Path, "transient");
        var catalog = new DriveCatalog(root.Path) { Serial = path => path == transient ? 0U : 1U, Files = static (path, _) => [Path.Combine(path, ReportName)] };

        await catalog.RefreshAsync([root.Path, transient], false, static () => { }, CancellationToken.None);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        var counts = new List<int>();
        await catalog.RefreshAsync([root.Path, transient], false, () => counts.Add(DriveMatches(catalog).Count), CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(1);
        await Assert.That(counts[^1]).IsEqualTo(SharedVolumes);
    }

    /// <summary>Preserves unrelated provider cancellation instead of treating it as a device event.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DriveProviderCancellation()
    {
        using var root = new SessionRoot();
        var catalog = new DriveCatalog(root.Path) { Roots = static () => throw new OperationCanceledException() };
        catalog.Request();
        catalog.Stop();
        await Assert.That(() => catalog.RunAsync(static () => { }, CancellationToken.None)).Throws<OperationCanceledException>();
    }

    /// <summary>Hotplug cancels a blocked pass while ordinary repairs coalesce without cancellation.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SupersededDriveScan()
    {
        using var root = new SessionRoot();
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var passes = 0;
        IEnumerable<string> Enumerate(string path, CancellationToken token)
        {
            passes++;
            if (passes == 1)
            {
                started.SetResult(token);
                _ = WaitHandle.WaitAny([token.WaitHandle, timeout.Token.WaitHandle]);
                return [Path.Combine(path, "obsolete-report.txt")];
            }

            return [Path.Combine(path, ReportName)];
        }

        var catalog = new DriveCatalog(Path.Combine(root.Path, DriveStateDirectory)) { Roots = () => [root.Path], Serial = static _ => 0, Files = Enumerate };
        var pump = catalog.RunAsync(static () => { }, timeout.Token);
        catalog.Request();
        var active = await started.Task.WaitAsync(timeout.Token);
        catalog.Request();
        await Assert.That(active.IsCancellationRequested).IsFalse();
        catalog.Invalidate();
        await Assert.That(active.IsCancellationRequested).IsTrue();
        catalog.Stop();
        await pump;
        await Assert.That(passes).IsEqualTo(SharedVolumes);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(Path.Combine(root.Path, ReportName));
        catalog.Invalidate();
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
    }

    /// <summary>Keeps both published volumes searchable if the final checkpoint cannot replace its file.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCheckpointFailure()
    {
        using var root = new SessionRoot();
        var first = Path.Combine(root.Path, "first");
        var second = Path.Combine(root.Path, "second");
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = static (path, _) => [Path.Combine(path, ReportName)] };

        // Both initial results can now arrive before either writer creates the database.
        // Seed a distinct volume so this fixture only obstructs the final checkpoint.
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        await Assert.That(File.Exists(Path.Combine(root.Path, SharedCacheName))).IsTrue();
        FileStream? blocker = null;
        void BlockCheckpoint()
        {
            if (blocker is null && DriveMatches(catalog).Count == SharedVolumes)
            {
                blocker = new(Path.Combine(root.Path, SharedCacheName), FileMode.Open, FileAccess.Read, FileShare.Read);
            }
        }

        try
        {
            await catalog.RefreshAsync([first, second], false, BlockCheckpoint, CancellationToken.None);
            await Assert.That(catalog.Status).StartsWith(PartialLabel);
            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        }
        finally
        {
            if (blocker is not null)
            {
                await blocker.DisposeAsync();
            }
        }
    }

    /// <summary>Publishes an in-memory generation when its database destination is obstructed.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveWriteFailure()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => [report] };
        void ObstructWrites() => Directory.CreateDirectory(Path.Combine(root.Path, SharedCacheName));

        await catalog.RefreshAsync([root.Path], false, ObstructWrites, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(report);
    }

    /// <summary>Releases the shared database when scanning is canceled.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCancellation()
    {
        using var root = new SessionRoot();
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = static (_, _) => throw new OperationCanceledException() };
        await Assert.That(() => catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None)).Throws<OperationCanceledException>();
        await using var cache = await DriveCache.OpenAsync(Path.Combine(root.Path, SharedCacheName), CancellationToken.None);
        using var pages = cache.ReadPages(root.Path).GetEnumerator();
        await Assert.That(pages.MoveNext()).IsFalse();
    }

    /// <summary>Access failure on one drive never invalidates a successful result from another.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task PartialDriveCache()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        var unavailable = Path.Combine(root.Path, "unavailable");
        var directory = Path.Combine(root.Path, "blocked");
        await File.WriteAllTextAsync(directory, "busy");
        var catalog = new DriveCatalog(directory) { Serial = static _ => 1, Files = (path, _) => path == unavailable ? throw new UnauthorizedAccessException() : [report] };
        await catalog.RefreshAsync([root.Path, unavailable], false, static () => { }, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(1);
        await Assert.That(DriveCatalog.ReadSerial(Path.GetPathRoot(root.Path)!)).IsNotEqualTo(0U);
    }

    /// <summary>Exercises bounded ranking, duplicate suppression, supersession and streaming publication.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DriveRanking()
    {
        const int FileCount = 4_100;
        using var root = new SessionRoot();
        var paths = new string[FileCount];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = Path.Combine(root.Path, $"{DriveTerm}{i}.txt");
        }

        var catalog = new DriveCatalog(root.Path) { Files = (_, _) => paths, Serial = static _ => 0 };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        var first = new SearchResult(ReportName, paths[0], SearchResultKind.File);
        SearchResult[] local = [first, first];
        await Assert.That(catalog.Search(string.Empty, local, static () => false, CancellationToken.None)).IsSameReferenceAs(local);
        await Assert.That(catalog.Search(DriveTerm, local, static () => true, CancellationToken.None).Count).IsEqualTo(1);
        var many = catalog.Search(DriveTerm, local, static () => false, CancellationToken.None);
        await Assert.That(many.Count).IsEqualTo(DriveLimit);
        await Assert.That(many[1].Target).IsEqualTo(paths[1]);
        var full = new List<SearchResult>();
        foreach (var path in paths.AsSpan(0, DriveLimit + 1).ToArray())
        {
            full.Add(new(ReportName, path, SearchResultKind.File));
        }

        await Assert.That(catalog.Search(DriveTerm, full, static () => false, CancellationToken.None).Count).IsEqualTo(DriveLimit);
        await Assert.That(catalog.Search("4099", [], static () => false, CancellationToken.None)[0].Target).IsEqualTo(paths[^1]);
    }

    /// <summary>Overlays pending writes without masking scan gaps or discarding progress.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PendingDriveWrites()
    {
        const string Count = "   ·   500 files";
        const string Complete = CompleteDriveLabel + Count;
        const string Partial = $"Partial index{Count}";
        const string Retry = "   ·   Retrying write watches: 1";
        await Assert.That(DriveCatalog.DescribeStatus(Complete, 1)).IsEqualTo(Partial + Retry);
        await Assert.That(DriveCatalog.DescribeStatus(Partial, 1)).IsEqualTo(Partial + Retry);
        await Assert.That(DriveCatalog.DescribeStatus(Complete, 0)).IsSameReferenceAs(Complete);
        await Assert.That(DriveCatalog.DescribeStatus(Partial, 0)).IsSameReferenceAs(Partial);
    }

    /// <summary>A newer query must discard matches from the first batch of a live filename search.</summary>
    /// <returns>Assertions after a real watcher publishes a batch larger than the result cap.</returns>
    [Test]
    public async Task LiveDriveSearchDropsPartialBatch()
    {
        const int Entries = 96;
        const int BatchCount = 2;
        using var root = new SessionRoot();
        using var signal = new SemaphoreSlim(0);
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        var catalog = new DriveCatalog(Path.Combine(root.Path, DriveStateDirectory)) { Roots = () => [root.Path], Serial = static _ => 0, Files = static (_, _) => [] };
        var pump = catalog.RunAsync(() => signal.Release(), timeout.Token);
        catalog.Request();
        try
        {
            while (!catalog.Status.StartsWith(CompleteDriveLabel, StringComparison.Ordinal))
            {
                await signal.WaitAsync(timeout.Token);
            }

            for (var i = 0; i < Entries; i++)
            {
                await File.WriteAllTextAsync(Path.Join(root.Path, $"report{i:D2}.txt"), string.Empty, timeout.Token);
            }

            while (catalog.Search("report95", [], static () => false, timeout.Token).Count == 0)
            {
                await signal.WaitAsync(timeout.Token);
            }

            var checks = 0;
            var partial = catalog.Search("report0", [], () => Interlocked.Increment(ref checks) == BatchCount, timeout.Token);
            await Assert.That(partial).IsEmpty();
            await Assert.That(checks).IsEqualTo(BatchCount);
            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(DriveLimit);
            await Assert.That(catalog.Search("report00", [], static () => false, timeout.Token).Count).IsEqualTo(1);
        }
        finally
        {
            catalog.Stop();
            await pump;
        }
    }

    /// <summary>Verifies real watch transitions against a populated cache.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task LiveDriveSearch()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        await File.WriteAllTextAsync(report, string.Empty);
        var catalog = new DriveCatalog(Path.Combine(root.Path, DriveStateDirectory)) { Roots = () => [root.Path], Serial = static _ => 0 };
        using var signal = new SemaphoreSlim(0);
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        var pump = catalog.RunAsync(() => signal.Release(), timeout.Token);
        catalog.Request();
        try
        {
            while (!catalog.Status.StartsWith(CompleteDriveLabel, StringComparison.Ordinal))
            {
                await signal.WaitAsync(timeout.Token);
            }

            var local = new SearchResult(ReportName, report, SearchResultKind.File);
            await Assert.That(catalog.Search(DriveTerm, [local], static () => false, timeout.Token).Count).IsEqualTo(1);
            var renamed = Path.Combine(root.Path, "new-report.txt");
            File.Move(report, renamed);
            while (DriveMatches(catalog) is not [{ Target: var target }] || target != renamed)
            {
                await signal.WaitAsync(timeout.Token);
            }

            await Assert.That(catalog.Search(DriveTerm, [local], static () => false, timeout.Token).Count).IsEqualTo(1);
            await Assert.That(catalog.Search(DriveTerm, [local], static () => true, timeout.Token)).IsEmpty();
            await Assert.That(() => catalog.Search(DriveTerm, [], static () => false, new(true))).Throws<OperationCanceledException>();
            await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(renamed);
            const string Updated = "content:updated";
            await Assert.That(catalog.Search(Updated, [], static () => false, timeout.Token).Count).IsEqualTo(0);
            await File.WriteAllTextAsync(renamed, "updated");
            while (catalog.Search(Updated, [], static () => false, timeout.Token).Count == 0)
            {
                await signal.WaitAsync(timeout.Token);
            }

            await Assert.That(catalog.Search(Updated, [], static () => true, timeout.Token).Count).IsEqualTo(0);
            File.Delete(renamed);
            while (DriveMatches(catalog).Count != 0)
            {
                await signal.WaitAsync(timeout.Token);
            }

            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
        }
        finally
        {
            catalog.Stop();
            await pump;
        }
    }

    /// <summary>Exercises cold queries, hotplug and coalesced UI delivery with a private drive.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DrivePublication()
    {
        var trace = await SessionTrace(ObserveDriveSearch);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Verifies setup and shutdown when no scan has run.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DriveFailures()
    {
        using var root = new SessionRoot();
        var catalog = new DriveCatalog(root.Path);
        catalog.Stop();
        await catalog.RunAsync(static () => { }, CancellationToken.None);
        await Assert.That(DriveCatalog.Recoverable(new InvalidOperationException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new ArgumentException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new System.Text.Json.JsonException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new OperationCanceledException())).IsFalse();
    }

    /// <summary>Validates keyboard escape, real toolbar messages and shutdown during a transfer.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task FilesKeyboard()
    {
        var trace = await SessionTrace(ExerciseFilesKeyboard);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks search callbacks from the window thread.</summary>
    /// <returns>Recorded delivery outcomes.</returns>
    private static List<string> ObserveDriveSearch()
    {
        using var root = new SessionRoot();
        var trace = new List<string>();
        var report = Path.Combine(root.Path, ReportName);
        File.WriteAllText(report, string.Empty);
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var catalog = new DriveCatalog(Path.Combine(root.Path, "cache")) { Roots = () => [root.Path], Serial = static _ => 0 };
        using var host = new Desktop(model, recovery) { Drives = catalog };
        host.Prepare(true);
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("/rep");
        model.Rank = host.Rank;
        model.State.SetQuery("/report");
        bool Ready()
        {
            host.Drain();
            return model.Rows.Exists(row => row.Target == report);
        }

        trace.Add(SpinWait.SpinUntil(Ready, WorkerTimeoutMilliseconds).ToString());
        model.State.SetQuery("/new");
        host.DrivesChanged();
        host.DrivesChanged();
        host.Drain();
        model.State.SetQuery(string.Empty);
        _ = host.Rank("apps", false);
        host.DrivesChanged();
        host.Drain();
        host.RequestRepair();
        var files = host.ProcessRequest(new(1, "open", "files", []));
        trace.Add((files.Result == "Files").ToString());
        const uint DeviceChange = 0x0219;
        _ = VeyloraRx.NativeMethods.SendMessage(host.Bar, DeviceChange, 0x8000, 0);
        host.DeviceChanged(0);
        host.DeviceChanged(0x8004);
        _ = host.Rank(DriveTerm, true);
        host.DrivesChanged();
        host.Drain();
        trace.Add((model.State.Page == ShellPage.Files).ToString());
        catalog.Stop();
        trace.Add(SpinWait.SpinUntil(() => host.DriveWorker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        trace.Add((model.DriveStatus is not null).ToString());
        host.CompleteQueries();
        trace.Add(SpinWait.SpinUntil(() => host.RankingWorker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        return trace;
    }

    /// <summary>Exercises the actual native notification handlers with owned temporary files.</summary>
    /// <returns>Observations on the private desktop.</returns>
    /// <exception cref="TimeoutException">The worker did not finish creating a folder.</exception>
    private static List<string> ExerciseFilesKeyboard()
    {
        const int Escape = 27;
        const uint Down = 0x100;
        const int Edit = 200;
        const int ViewChoices = 6;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        host.DeviceChanged(0x8000);
        fixture.Open();
        _ = VeyloraRx.NativeMethods.SendMessage(host.Panel, CommandMessage, Desktop.ViewButton, 0);
        var trace = new List<string> { (fixture.Count == ViewChoices).ToString() };
        var key = new NativeMessage { Window = VeyloraRx.NativeMethods.GetDlgItem(host.Panel, Edit), Message = Down, Word = Escape };
        trace.Add(host.RouteKey(key, out _).ToString());
        fixture.Wait(1);
        trace.Add(host.RouteKey(key, out _).ToString());
        trace.Add((fixture.Model.State.Page == ShellPage.Closed).ToString());
        fixture.Open();
        host.Navigate(fixture.Child);
        fixture.Wait(0);
        host.FileCommand("new");
        fixture.Model.State.SetQuery("Shutdown");
        fixture.Choose(0);
        if (!SpinWait.SpinUntil(() => host.FileOperation.IsCompleted, WorkerTimeoutMilliseconds))
        {
            throw new TimeoutException("Create folder did not finish.");
        }

        return trace;
    }

    /// <summary>Runs a search without superseding the request.</summary>
    /// <param name="catalog">Active read image.</param>
    /// <returns>Matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyList<SearchResult> DriveMatches(DriveCatalog catalog) =>
        catalog.Search(DriveTerm, [], static () => false, CancellationToken.None);
}
