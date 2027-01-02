// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security;
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies bounded filename overlays without touching user-owned drives.</summary>
public sealed class DriveUpdatesTests
{
    /// <summary>Bounds asynchronous fixture waits.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Child directory used in subtree changes.</summary>
    private const string NestedName = "nested";

    /// <summary>Filename substring retained across rename assertions.</summary>
    private const string Needle = "Needle";

    /// <summary>Filename within entered directory fixtures.</summary>
    private const string NeedleFile = "Needle.txt";

    /// <summary>Filename substring for superseded metadata.</summary>
    private const string Racing = "Racing";

    /// <summary>Security exception test variant.</summary>
    private const int SecurityFailure = 2;

    /// <summary>Invalid argument test variant.</summary>
    private const int ArgumentFailure = 3;

    /// <summary>Excluded fixture cache directory.</summary>
    private const string CacheName = "cache";

    /// <summary>Unblocks startup and releases existing watches if a later provider faults.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatchStartupFailure()
    {
        var first = Path.GetFullPath(Needle);
        using var watch = new DriveUpdatesFakeWatch();
        using var updates = new DriveUpdates(
            [first, NestedName],
            CacheName,
            static () => { },
            static () => { },
            (path, _, _, _) => path == first ? watch : throw new FormatException(),
            File.GetAttributes,
            (TimeoutSeconds, TimeoutSeconds));
        await Assert.That(() => updates.Ready.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).Throws<FormatException>();
        await Assert.That(() => updates.Completion).Throws<FormatException>();
        await Assert.That(watch.Disposed).IsTrue();
    }

    /// <summary>Ensures a removed subtree and duplicates cannot hide subsequent matches on one page.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EligiblePageResults()
    {
        const int Depth = 180;
        using var fixture = new DriveUpdatesFixture();
        var removed = Path.Combine(fixture.Root.FullName, "gone");
        var stale = Path.Combine(removed, NeedleFile);
        var survivor = Path.Combine(fixture.Root.FullName, NeedleFile);
        var longPart = new string('z', Depth);
        var deep = Path.Combine(fixture.Root.FullName, longPart, longPart, longPart, NeedleFile);
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(removed);
        await fixture.ChangedAsync();
        var page = DrivePage.Create([stale, stale, survivor, survivor, deep]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matches = new List<string>();
        const int Limit = 2;
        page.Search(Needle, matches, Limit, seen, updates);
        await Assert.That(matches.Count).IsEqualTo(Limit);
        await Assert.That(matches[0]).IsEqualTo(survivor);
        await Assert.That(matches[1]).IsEqualTo(deep);
        matches.Clear();
        page.Search(Needle, matches, Limit, null, updates);
        await Assert.That(matches.Count).IsEqualTo(Limit);
        await Assert.That(matches[0]).IsEqualTo(survivor);
        await Assert.That(matches[1]).IsEqualTo(survivor);
        matches.Clear();
        page.Search(Needle, matches, Limit, seen, null);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(stale);
        matches.Clear();
        var before = GC.GetAllocatedBytesForCurrentThread();
        page.Search(Needle, matches, Limit, seen, updates);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Verifies repeated query hits, misses and ancestor lookups reuse all path storage.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LiveQueryReuse()
    {
        using var fixture = new DriveUpdatesFixture();
        var directory = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "reports"));
        var file = Path.Combine(directory.FullName, NeedleFile);
        var other = Path.Combine(fixture.Root.FullName, "sibling", "other.txt");
        await File.WriteAllTextAsync(file, string.Empty);
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(directory.FullName);
        await fixture.ChangedAsync();
        var matches = new List<string>(1);
        const int Repetitions = 1024;
        bool Query()
        {
            matches.Clear();
            updates.Find("absent", matches, 1);
            updates.Find(Needle, matches, 1);
            return matches.Count == 1 && matches[0] == file && updates.Contains(file) && !updates.Contains(other);
        }

        await Assert.That(Query()).IsTrue();
        var correct = true;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Repetitions; i++)
        {
            correct &= Query();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(correct).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Prevents recursive enumeration when an ancestor of an entered directory is hidden.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task HiddenAncestorStopsTraversal()
    {
        using var fixture = new DriveUpdatesFixture();
        var hidden = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "hidden-parent"));
        var directory = Directory.CreateDirectory(Path.Combine(hidden.FullName, NestedName));
        var child = Path.Combine(directory.FullName, NeedleFile);
        await File.WriteAllTextAsync(child, string.Empty);
        var accessed = false;
        fixture.Attributes = path =>
        {
            accessed |= path == child;
            return path == hidden.FullName ? FileAttributes.Hidden : File.GetAttributes(path);
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(directory.FullName);
        await fixture.ChangedAsync();
        await Assert.That(accessed).IsFalse();
        await Assert.That(updates.Contains(child)).IsTrue();
    }

    /// <summary>Stops an entered subtree when its parent becomes inaccessible.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InaccessibleDirectoryParent()
    {
        using var fixture = new DriveUpdatesFixture();
        var directory = Path.Combine(fixture.Root.FullName, NestedName);
        fixture.Attributes = path => path == directory ? FileAttributes.Directory : throw new UnauthorizedAccessException();
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(directory);
        await fixture.ChangedAsync();
        await Assert.That(updates.Contains(directory)).IsTrue();
        await Assert.That(updates.Partial).IsFalse();
    }

    /// <summary>Exercises shutdown, overflow, and superseding events while traversal is entering a subtree.</summary>
    /// <param name="kind">The concurrent event variant.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task StopsSupersededDirectoryScan(int kind)
    {
        using var fixture = new DriveUpdatesFixture();
        var directory = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "raced"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, NeedleFile), string.Empty);
        var checks = 0;
        fixture.Attributes = path =>
        {
            if (path == fixture.Root.FullName && Interlocked.Increment(ref checks) == 1)
            {
                switch (kind)
                {
                    case 0:
                    {
                        fixture.Updates!.Dispose();
                        break;
                    }

                    case 1:
                    {
                        fixture.Watch.Failed();
                        break;
                    }

                    default:
                    {
                        fixture.Watch.Changed(directory.FullName);
                        break;
                    }
                }
            }

            return File.GetAttributes(path);
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(directory.FullName);
        if (kind == 0)
        {
            await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        }
        else
        {
            await fixture.ChangedAsync();
        }

        await Assert.That(updates.Contains(directory.FullName)).IsTrue();
    }

    /// <summary>A new ancestor event suppresses an entire stale scan before the overlay reaches its limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AncestorChangeDuringScan()
    {
        const int Capacity = 3;
        using var fixture = new DriveUpdatesFixture();
        var parent = Path.Combine(fixture.Root.FullName, "projects");
        var nested = Directory.CreateDirectory(Path.Combine(parent, NestedName));
        var first = Path.Combine(nested.FullName, NeedleFile);
        await File.WriteAllTextAsync(first, string.Empty);
        await File.WriteAllTextAsync(Path.Combine(nested.FullName, "second.txt"), string.Empty);
        var reads = 0;
        var removed = false;
        fixture.Attributes = path =>
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.Directory) == 0)
            {
                reads++;
                removed = true;
                fixture.Watch.Changed(parent);
            }

            return removed && path == parent ? FileAttributes.Hidden : attributes;
        };
        var updates = await fixture.StartAsync(entries: Capacity);
        fixture.Watch.Changed(nested.FullName);
        await fixture.ChangedAsync();
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(".txt", matches, Capacity);
        await Assert.That(reads).IsEqualTo(1);
        await Assert.That(matches.Count).IsZero();
        await Assert.That(updates.Contains(first)).IsTrue();
        await Assert.That(fixture.Overflows).IsZero();
        await Assert.That(updates.Partial).IsFalse();
    }

    /// <summary>Unrelated updates keep a similarly named directory and its nested children searchable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SiblingChangeDuringTraversal()
    {
        using var fixture = new DriveUpdatesFixture();
        var stale = Path.Combine(fixture.Root.FullName, "logs");
        var sibling = Path.Combine(fixture.Root.FullName, "logs-current");
        var child = Directory.CreateDirectory(Path.Combine(sibling, NestedName));
        var file = Path.Combine(child.FullName, NeedleFile);
        await File.WriteAllTextAsync(file, string.Empty);
        var changed = false;
        fixture.Attributes = path =>
        {
            if (path == fixture.Root.FullName && !changed)
            {
                changed = true;
                fixture.Watch.Changed(stale);
            }

            return File.GetAttributes(path);
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(sibling);
        await fixture.ChangedAsync();
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(file);
        await Assert.That(updates.Contains(stale)).IsTrue();
    }

    /// <summary>Excludes cache descendants and preserves newer individual file events during traversal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FiltersEnteredCacheAndNewerFiles()
    {
        using var fixture = new DriveUpdatesFixture();
        var cache = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, CacheName));
        await File.WriteAllTextAsync(Path.Combine(cache.FullName, NeedleFile), string.Empty);
        var file = Path.Combine(fixture.Root.FullName, NeedleFile);
        await File.WriteAllTextAsync(file, string.Empty);
        var checks = 0;
        fixture.Attributes = path =>
        {
            if (path == fixture.Root.FullName && Interlocked.Increment(ref checks) == 1)
            {
                fixture.Watch.Changed(file);
            }

            return File.GetAttributes(path);
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(fixture.Root.FullName);
        await fixture.ChangedAsync();
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(file);
    }

    /// <summary>Streams entered descendants, suppresses moved and removed trees, and respects path boundaries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TracksDirectorySubtrees()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync();
        var oldDirectory = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "old"));
        var nested = Directory.CreateDirectory(Path.Combine(oldDirectory.FullName, NestedName));
        var oldFile = Path.Combine(nested.FullName, NeedleFile);
        await File.WriteAllTextAsync(oldFile, string.Empty);
        fixture.Watch.Changed(oldDirectory.FullName);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(oldFile);
        var newDirectory = Path.Combine(fixture.Root.FullName, "new");
        Directory.Move(oldDirectory.FullName, newDirectory);
        fixture.Watch.Renamed(oldDirectory.FullName, newDirectory);
        await Assert.That(updates.Contains(oldFile)).IsTrue();
        await Assert.That(updates.Contains(Path.Combine(fixture.Root.FullName, "older", NeedleFile))).IsFalse();
        await fixture.ChangedAsync();
        matches.Clear();
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(Path.Combine(newDirectory, NestedName, NeedleFile));
        Directory.Delete(newDirectory, true);
        fixture.Watch.Changed(newDirectory);
        matches.Clear();
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
        await fixture.ChangedAsync();
        await Assert.That(fixture.Overflows).IsEqualTo(0);
    }

    /// <summary>Bounds entered subtree memory and requests a replacement when its budget is exhausted.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BoundsEnteredSubtree()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync(entries: 1);
        var directory = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "entered"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, NeedleFile), string.Empty);
        fixture.Watch.Changed(directory.FullName);
        await fixture.ChangedAsync();
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(updates.Partial).IsTrue();
        await Assert.That(fixture.Overflows).IsEqualTo(1);
    }

    /// <summary>Suppresses cached creates, both rename paths, and deleted paths while retaining fresh matches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TracksCreatesRenamesAndDeletes()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync();
        var oldPath = Path.Combine(fixture.Root.FullName, "Old-Needle.txt");
        var newPath = Path.Combine(fixture.Root.FullName, "New-Needle.txt");
        await File.WriteAllTextAsync(oldPath, string.Empty);
        fixture.Watch.Changed(oldPath);
        fixture.Watch.Changed(oldPath);
        await Assert.That(updates.Contains(oldPath.ToUpperInvariant())).IsTrue();
        await Assert.That(updates.Contains(newPath)).IsFalse();
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("NEEDLE", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(oldPath);
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        matches.Clear();
        updates.Find("absent", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
        File.Move(oldPath, newPath);
        fixture.Watch.Renamed(oldPath, newPath);
        await Assert.That(updates.Contains(oldPath)).IsTrue();
        await Assert.That(updates.Contains(newPath)).IsTrue();
        await fixture.ChangedAsync();
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(newPath);
        File.Delete(newPath);
        fixture.Watch.Changed(newPath);
        await fixture.ChangedAsync();
        matches.Clear();
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(updates.Partial).IsFalse();
    }

    /// <summary>Preserves the latest case without charging the same key twice or publishing stale metadata.</summary>
    /// <param name="duringLookup">Deliver the rename while metadata is in flight.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CaseOnlyRename(bool duringLookup)
    {
        using var fixture = new DriveUpdatesFixture();
        var first = Path.Combine(fixture.Root.FullName, NeedleFile);
        var renamed = Path.Combine(fixture.Root.FullName, "NEEDLE.TXT");
        var observed = string.Empty;
        fixture.Attributes = path =>
        {
            if (path == first && duringLookup)
            {
                fixture.Watch.Renamed(first, renamed);
            }

            if (path != fixture.Root.FullName)
            {
                observed = path;
            }

            return FileAttributes.Normal;
        };
        var updates = await fixture.StartAsync(entries: 1, characters: first.Length);
        if (duringLookup)
        {
            fixture.Watch.Changed(first);
            await fixture.ChangedAsync();
        }
        else
        {
            fixture.Watch.Renamed(first, renamed);
        }

        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(renamed);
        await Assert.That(observed).IsEqualTo(renamed);
        await Assert.That(updates.Contains(first)).IsTrue();
        await Assert.That(fixture.Overflows).IsZero();
    }

    /// <summary>Replaces old child spelling when a renamed directory is streamed into the overlay.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CaseOnlyParentRename()
    {
        using var fixture = new DriveUpdatesFixture();
        var oldParent = Path.Combine(fixture.Root.FullName, "reports");
        var parent = Directory.CreateDirectory(Path.Combine(fixture.Root.FullName, "Reports"));
        var file = Path.Combine(parent.FullName, NeedleFile);
        await File.WriteAllTextAsync(file, string.Empty);
        var original = Path.Combine(oldParent, NeedleFile);
        fixture.Attributes = path => path == original ? FileAttributes.Normal : FileAttributes.Directory;
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(original);
        await fixture.ChangedAsync();
        fixture.Attributes = File.GetAttributes;
        fixture.Watch.Renamed(oldParent, parent.FullName);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(file);
        await Assert.That(updates.Contains(original)).IsTrue();
    }

    /// <summary>Excludes the complete cache subtree while preserving similarly named sibling files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExcludesCacheAndSidecars()
    {
        using var fixture = new DriveUpdatesFixture { Attributes = static _ => FileAttributes.Normal };
        var updates = await fixture.StartAsync();
        var cache = Path.Combine(fixture.Root.FullName, CacheName);
        var sidecar = Path.Combine(cache, "names.sqlite-wal");
        fixture.Watch.Changed(cache);
        fixture.Watch.Changed(sidecar);
        var sibling = $"{cache}-visible.txt";
        fixture.Watch.Changed(sibling);
        await fixture.ChangedAsync();
        await Assert.That(updates.Contains(cache)).IsFalse();
        await Assert.That(updates.Contains(sidecar)).IsFalse();
        List<string> matches = [];
        updates.Find("visible", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(sibling);
    }

    /// <summary>Filters hidden, system, offline, reparse, recall, and directory metadata without opening contents.</summary>
    /// <param name="attributes">Metadata to reject.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(FileAttributes.Hidden)]
    [Arguments(FileAttributes.System)]
    [Arguments(FileAttributes.Offline)]
    [Arguments(FileAttributes.ReparsePoint)]
    [Arguments(FileAttributes.Directory)]
    [Arguments((FileAttributes)0x40000)]
    [Arguments((FileAttributes)0x400000)]
    public async Task RejectsExcludedFiles(FileAttributes attributes)
    {
        using var fixture = new DriveUpdatesFixture { Attributes = _ => attributes };
        var updates = await fixture.StartAsync();
        var file = Path.Combine(fixture.Root.FullName, "Excluded.txt");
        fixture.Watch.Changed(file);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Excluded", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(updates.Contains(file)).IsTrue();
    }

    /// <summary>Prevents nested files beneath excluded directories from leaking into the overlay.</summary>
    /// <param name="rootAttributes">Whether excluded metadata belongs to the explicit root.</param>
    /// <param name="attributes">Metadata applied to the directory.</param>
    /// <param name="visible">Expected file visibility.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, FileAttributes.Hidden, false)]
    [Arguments(false, FileAttributes.System, false)]
    [Arguments(false, FileAttributes.ReparsePoint, false)]
    [Arguments(false, FileAttributes.Directory, true)]
    [Arguments(true, FileAttributes.Hidden | FileAttributes.System, true)]
    [Arguments(true, FileAttributes.Offline, false)]
    public async Task ChecksDirectoryAncestors(bool rootAttributes, FileAttributes attributes, bool visible)
    {
        using var fixture = new DriveUpdatesFixture();
        var parent = Path.Combine(fixture.Root.FullName, "parent");
        var file = Path.Combine(parent, "Child.txt");
        var target = rootAttributes ? fixture.Root.FullName : parent;
        fixture.Attributes = path =>
        {
            var directoryAttributes = path == target ? attributes : FileAttributes.Directory;
            return path == file ? FileAttributes.Normal : directoryAttributes;
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(file);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Child", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(visible ? 1 : 0);
    }

    /// <summary>Isolates ordinary metadata access failures as suppression entries.</summary>
    /// <param name="kind">Failure variant.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task IsolatesMetadataFailures(int kind)
    {
        List<string> lookups = [];
        FileAttributes Deny(string path)
        {
            lookups.Add(path);
            throw Failure(kind);
        }

        using var fixture = new DriveUpdatesFixture { Attributes = Deny };
        var updates = await fixture.StartAsync();
        var file = Path.Combine(fixture.Root.FullName, "Denied.txt");
        fixture.Watch.Changed(file);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Denied", matches, 1);
        await Assert.That(lookups.Count).IsEqualTo(1);
        await Assert.That(lookups[0]).IsEqualTo(file);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(updates.Contains(file)).IsTrue();
    }

    /// <summary>Reports unavailable watchers while still accepting events from independent connected roots.</summary>
    /// <param name="kind">Failure variant.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task ContinuesAfterWatcherFailure(int kind)
    {
        using var fixture = new DriveUpdatesFixture();
        var unavailable = Path.Combine(fixture.Root.FullName, "missing");
        fixture.WatchFactory = (root, changed, renamed, failed) =>
        {
            if (root == unavailable)
            {
                throw Failure(kind);
            }

            fixture.Watch.Changed = changed;
            fixture.Watch.Renamed = renamed;
            fixture.Watch.Failed = failed;
            return fixture.Watch;
        };
        fixture.Attributes = static _ => FileAttributes.Normal;
        var updates = await fixture.StartAsync([unavailable, fixture.Root.FullName, fixture.Root.FullName]);
        await Assert.That(updates.Partial).IsTrue();
        await fixture.ChangedAsync();
        var file = Path.Combine(fixture.Root.FullName, "Connected.txt");
        fixture.Watch.Changed(file);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Connected", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(file);
        await Assert.That(fixture.Overflows).IsEqualTo(0);
    }

    /// <summary>Bounds retained entry and character budgets and requests only one replacement.</summary>
    /// <param name="characterLimit">Whether characters exhaust before entries.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BoundsBurstAndSignalsOverflowOnce(bool characterLimit)
    {
        using var fixture = new DriveUpdatesFixture { Attributes = static _ => FileAttributes.Normal };
        var file = Path.Combine(fixture.Root.FullName, "First.txt");
        var updates = await fixture.StartAsync(entries: 1, characters: characterLimit ? file.Length - 1 : int.MaxValue);
        fixture.Watch.Changed(file);
        fixture.Watch.Changed(Path.Combine(fixture.Root.FullName, "Second.txt"));
        fixture.Watch.Failed();
        await fixture.ChangedAsync();
        await Assert.That(updates.Partial).IsTrue();
        await Assert.That(updates.Contains(Path.Combine(fixture.Root.FullName, "Unknown.txt"))).IsTrue();
        await Assert.That(fixture.Overflows).IsEqualTo(1);
        fixture.Watch.Failed();
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(fixture.Overflows).IsEqualTo(1);
    }

    /// <summary>Repairs once during a blocked metadata call and immediately withdraws visible names.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OverflowDuringBlockedMetadata()
    {
        const int Events = 32_768;
        using var fixture = new DriveUpdatesFixture();
        using var resume = new ManualResetEventSlim();
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Path.Combine(fixture.Root.FullName, NeedleFile);
        var second = Path.Combine(fixture.Root.FullName, Racing);
        var checks = 0;
        fixture.Attributes = path =>
        {
            if (path != first && path != fixture.Root.FullName)
            {
                _ = Interlocked.Increment(ref checks);
                _ = blocked.TrySetResult();
                _ = resume.Wait(TimeSpan.FromSeconds(TimeoutSeconds));
            }

            return FileAttributes.Normal;
        };

        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(first);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Needle, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        matches.Clear();
        try
        {
            fixture.Watch.Changed(second);
            fixture.Watch.Changed(Path.Combine(fixture.Root.FullName, NestedName));
            await blocked.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            fixture.Watch.Failed();
            DrivePage.Create([first]).Search(Needle, matches, 1, null, updates);
            updates.Find(Needle, matches, 1);
            await Assert.That(matches.Count).IsEqualTo(0);
            for (var index = 0; index < Events; index++)
            {
                fixture.Watch.Renamed(first, second);
                fixture.Watch.Failed();
            }

            await fixture.ChangedAsync();
            await Assert.That(fixture.Overflows).IsEqualTo(1);
            await Assert.That(updates.Completion.IsCompleted).IsFalse();
        }
        finally
        {
            resume.Set();
        }

        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(checks).IsEqualTo(1);
        updates.Find(string.Empty, matches, Events);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(fixture.Overflows).IsEqualTo(1);
    }

    /// <summary>Processes a large burst across independently bounded metadata batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BoundsEachMetadataBatch()
    {
        const int Files = 129;
        using var fixture = new DriveUpdatesFixture { Attributes = static _ => FileAttributes.Normal };
        var updates = await fixture.StartAsync();
        for (var index = 0; index < Files; index++)
        {
            fixture.Watch.Changed(Path.Combine(fixture.Root.FullName, $"Burst-{index}.txt"));
        }

        await fixture.ChangedAsync();
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Burst", matches, Files);
        await Assert.That(matches.Count).IsEqualTo(Files);
    }

    /// <summary>Rejects metadata results superseded by an event during the metadata check.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SupersedesInFlightMetadataAndKeepsQueriesMemoryOnly()
    {
        using var fixture = new DriveUpdatesFixture();
        var file = Path.Combine(fixture.Root.FullName, "Racing.txt");
        var checks = 0;
        fixture.Attributes = path =>
        {
            if (path == file && Interlocked.Increment(ref checks) == 1)
            {
                fixture.Watch.Changed(file);
            }

            return FileAttributes.Normal;
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(file);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find(Racing, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
        await fixture.ChangedAsync();
        updates.Find(Racing, matches, 1);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(file);
        var beforeQueries = checks;
        updates.Find(Racing, matches, 1);
        _ = updates.Contains(file);
        await Assert.That(checks).IsEqualTo(beforeQueries);
    }

    /// <summary>Stops late callbacks and completes the worker after disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DisposesPendingWorkerAndIgnoresLateEvents()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync();
        var file = Path.Combine(fixture.Root.FullName, "Pending.txt");
        fixture.Watch.Changed(file);
        updates.Dispose();
        updates.Dispose();
        fixture.Watch.Changed(Path.Combine(fixture.Root.FullName, "Late.txt"));
        fixture.Watch.Failed();
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(fixture.Watch.Disposed).IsTrue();
        await Assert.That(updates.Contains(Path.Combine(fixture.Root.FullName, "Late.txt"))).IsFalse();
        await Assert.That(fixture.Overflows).IsEqualTo(0);
    }

    /// <summary>Closes a watch that finishes initialization after its owner was disposed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DisposesWatchCreatedAfterShutdown()
    {
        using var fixture = new DriveUpdatesFixture();
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var updates = new DriveUpdates(
            [fixture.Root.FullName],
            Path.Combine(fixture.Root.FullName, CacheName),
            static () => { },
            static () => { },
            (_, _, _, _) =>
            {
                started.SetResult();
                _ = release.Wait(TimeSpan.FromSeconds(TimeoutSeconds));
                return fixture.Watch;
            },
            File.GetAttributes,
            (1, int.MaxValue));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        updates.Dispose();
        release.Set();
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(fixture.Watch.Disposed).IsTrue();
    }

    /// <summary>Returns promptly from disposal while an operating-system metadata call is blocked.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DisposesWithoutWaitingForMetadata()
    {
        using var fixture = new DriveUpdatesFixture();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lookups = 0;
        fixture.Attributes = path =>
        {
            lookups++;
            _ = entered.TrySetResult();
            _ = release.Wait(TimeSpan.FromSeconds(TimeoutSeconds));
            return FileAttributes.Hidden;
        };
        var updates = await fixture.StartAsync();
        fixture.Watch.Renamed(Path.Combine(fixture.Root.FullName, "Blocked.txt"), Path.Combine(fixture.Root.FullName, NeedleFile));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        updates.Dispose();
        await Assert.That(updates.Completion.IsCompleted).IsFalse();
        release.Set();
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(fixture.Watch.Disposed).IsTrue();
        await Assert.That(lookups).IsEqualTo(1);
    }

    /// <summary>Bounds ancestor walking and rejects paths outside the watched roots.</summary>
    /// <param name="deep">Whether the synthetic path exceeds the depth bound.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BoundsAncestorsAndRejectsUnwatchedPaths(bool deep)
    {
        using var fixture = new DriveUpdatesFixture { Attributes = static _ => FileAttributes.Normal };
        var updates = await fixture.StartAsync();
        var path = Path.Combine(Path.GetPathRoot(fixture.Root.FullName)!, "Outside.txt");
        if (deep)
        {
            const int Depth = 258;
            path = fixture.Root.FullName;
            for (var index = 0; index < Depth; index++)
            {
                path = Path.Combine(path, "a");
            }

            path = Path.Combine(path, "Outside.txt");
        }

        fixture.Watch.Changed(path);
        await fixture.ChangedAsync();
        List<string> matches = [];
        updates.Find("Outside", matches, 1);
        await Assert.That(matches.Count).IsEqualTo(0);
    }

    /// <summary>Validates required callbacks and roots before starting work.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ValidatesRequiredArguments()
    {
        using var fixture = new DriveUpdatesFixture();
        await Assert.That(() => new DriveUpdates(null!, fixture.Root.FullName, static () => { }, static () => { })).Throws<ArgumentNullException>();
        await Assert.That(() => new DriveUpdates([], fixture.Root.FullName, null!, static () => { })).Throws<ArgumentNullException>();
        await Assert.That(() => new DriveUpdates([], fixture.Root.FullName, static () => { }, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Leaves unexpected programming failures observable through worker completion.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExposesUnexpectedMetadataFailures()
    {
        using var fixture = new DriveUpdatesFixture { Attributes = static _ => throw new InvalidOperationException() };
        var updates = await fixture.StartAsync();
        fixture.Watch.Changed(Path.Combine(fixture.Root.FullName, "Unexpected.txt"));
        await Assert.That(async () => await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).Throws<InvalidOperationException>();
    }

    /// <summary>Creates one of the expected operating-system failures.</summary>
    /// <param name="kind">Failure variant.</param>
    /// <returns>The expected failure.</returns>
    private static Exception Failure(int kind) => kind switch
    {
        0 => new IOException(),
        1 => new UnauthorizedAccessException(),
        SecurityFailure => new SecurityException(),
        ArgumentFailure => new ArgumentException(),
        _ => new NotSupportedException(),
    };
}
