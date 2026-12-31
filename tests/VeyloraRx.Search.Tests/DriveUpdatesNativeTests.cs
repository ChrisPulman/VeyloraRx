// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Checks actual filename watches and explicit native event routing in disposable folders.</summary>
public sealed class DriveUpdatesNativeTests
{
    /// <summary>Bounds native event arrival.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Verifies that content changes refresh predicates without retiring unchanged filenames.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TracksDriveWrites()
    {
        using var fixture = new DriveUpdatesFixture();
        var root = fixture.Root.FullName;
        const string Note = "note.txt";
        var path = Path.Combine(root, Note);
        await File.WriteAllTextAsync(path, "a");
        var updates = await fixture.StartAsync();
        updates.TrackWrites();
        await fixture.ChangedAsync();
        await File.WriteAllTextAsync(path, "different");
        await fixture.ChangedAsync();
        await Assert.That(updates.Contains(path)).IsFalse();
        updates.OnWrite(this, new(WatcherChangeTypes.Changed, root, Note));
        updates.TrackWrites();
        updates.OnWrite(this, new(WatcherChangeTypes.Changed, root, "cache"));
        updates.OnWrite(this, new(WatcherChangeTypes.Changed, root, Note));
        await fixture.ChangedAsync();
        updates.OnWriteError(this, new(new InternalBufferOverflowException()));
        await updates.Completion;
        await Assert.That(fixture.Overflows).IsEqualTo(1);
    }

    /// <summary>Tracks partial metadata support if a volume disappears before the first query.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MissingWriteRoot()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync([Path.Join(fixture.Root.FullName, "unmounted")]);
        updates.TrackWrites();
        await fixture.ChangedAsync();
        await Assert.That(updates.Partial).IsTrue();
    }

    /// <summary>Retries missing roots independently while healthy roots continue reporting writes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RecoversWriteRoots()
    {
        using var fixture = new DriveUpdatesFixture();
        var parent = fixture.Root.FullName;
        var healthy = Directory.CreateDirectory(Path.Join(parent, "healthy")).FullName;
        var first = Path.Join(parent, "first");
        var second = Path.Join(parent, "second");
        var updates = await fixture.StartAsync([healthy, first, second, first]);
        updates.TrackWrites();
        await fixture.ChangedAsync();
        const int Missing = 2;
        await Assert.That(updates.PendingWrites).IsEqualTo(Missing);
        updates.TrackWrites();
        await File.WriteAllTextAsync(Path.Join(healthy, "active.txt"), "first");
        await fixture.ChangedAsync();
        _ = Directory.CreateDirectory(first);
        await WaitForRootsAsync(1);
        await Assert.That(updates.Partial).IsTrue();
        _ = Directory.CreateDirectory(second);
        await WaitForRootsAsync(0);
        await Assert.That(updates.Partial).IsFalse();
        updates.TrackWrites();
        await File.WriteAllTextAsync(Path.Join(second, "recovered.txt"), "updated");
        await fixture.ChangedAsync();
        await Assert.That(fixture.Overflows).IsEqualTo(0);

        async Task WaitForRootsAsync(int count)
        {
            do
            {
                await fixture.ChangedAsync();
            }
            while (updates.PendingWrites != count);
        }
    }

    /// <summary>Retires a pending retry on overflow even before disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OverflowStopsWriteRecovery()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await fixture.StartAsync([Path.Join(fixture.Root.FullName, "absent")]);
        updates.TrackWrites();
        await fixture.ChangedAsync();
        updates.OnWriteError(this, new(new InternalBufferOverflowException()));
        await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(fixture.Overflows).IsEqualTo(1);
    }

    /// <summary>Receives create, rename, and delete events from a recursive native watch.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatchesNestedFileNames()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRxUpdatesNative-");
        try
        {
            var nested = root.CreateSubdirectory("nested");
            var notifications = Channel.CreateUnbounded<bool>();
            var overflows = 0;
            var updates = new DriveUpdates([root.FullName], Path.Combine(root.FullName, "cache"), () => _ = notifications.Writer.TryWrite(true), () => overflows++);
            try
            {
                await updates.Ready.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
                var original = Path.Combine(nested.FullName, "Original.txt");
                var renamed = Path.Combine(nested.FullName, "Renamed.txt");
                await File.WriteAllTextAsync(original, string.Empty);
                await notifications.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
                List<string> matches = [];
                updates.Find("Original", matches, 1);
                await Assert.That(matches.Count).IsEqualTo(1);
                await Assert.That(matches[0]).IsEqualTo(original);
                File.Move(original, renamed);
                await notifications.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
                await Assert.That(updates.Contains(original)).IsTrue();
                await Assert.That(updates.Contains(renamed)).IsTrue();
                matches.Clear();
                updates.Find("Renamed", matches, 1);
                await Assert.That(matches.Count).IsEqualTo(1);
                await Assert.That(matches[0]).IsEqualTo(renamed);
                File.Delete(renamed);
                await notifications.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
                matches.Clear();
                updates.Find("Renamed", matches, 1);
                await Assert.That(matches.Count).IsEqualTo(0);
                await Assert.That(overflows).IsEqualTo(0);
            }
            finally
            {
                updates.Dispose();
                await updates.Completion.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Forwards native payloads and watches only recursive filename notifications.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RoutesNativeEvents()
    {
        using var fixture = new DriveUpdatesFixture();
        using var native = new FileSystemWatcher(fixture.Root.FullName);
        var paths = new List<string>();
        var errors = 0;
        using var watcher = new DriveUpdatesWatch(native, paths.Add, (oldPath, newPath) => paths.AddRange([oldPath, newPath]), () => errors++);
        watcher.OnChanged(watcher, new(WatcherChangeTypes.Created, fixture.Root.FullName, "Created.txt"));
        watcher.OnRenamed(watcher, new(WatcherChangeTypes.Renamed, fixture.Root.FullName, "New.txt", "Old.txt"));
        watcher.OnError(watcher, new(new InternalBufferOverflowException()));
        const int ExpectedPaths = 3;
        await Assert.That(paths.Count).IsEqualTo(ExpectedPaths);
        await Assert.That(paths[0]).IsEqualTo(Path.Combine(fixture.Root.FullName, "Created.txt"));
        await Assert.That(paths[1]).IsEqualTo(Path.Combine(fixture.Root.FullName, "Old.txt"));
        await Assert.That(paths[^1]).IsEqualTo(Path.Combine(fixture.Root.FullName, "New.txt"));
        await Assert.That(errors).IsEqualTo(1);
        await Assert.That(native.NotifyFilter).IsEqualTo(NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes);
        await Assert.That(native.IncludeSubdirectories).IsTrue();
    }

    /// <summary>Closes a native watcher if its root disappears between creation and activation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ClosesWatcherWhenActivationFails()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRxUpdatesGone-");
        using var native = new FileSystemWatcher(root.FullName);
        root.Delete();
        await Assert.That(() => new DriveUpdatesWatch(native, static _ => { }, static (_, _) => { }, static () => { })).Throws<Exception>();
        await Assert.That(native.EnableRaisingEvents).IsFalse();
    }
}
