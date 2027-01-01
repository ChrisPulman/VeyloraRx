// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks bounded navigation requests against drive and search projections.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks repeated folder and drive eligibility without creating path strings.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FolderMenuEligibilityAllocations()
    {
        const int Iterations = 1024;
        using var root = new SessionRoot();
        var indexes = new int[ExplorerTabs.TabLimit];
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i] = i;
            _ = Directory.CreateDirectory(Path.Join(root.Path, $"Folder{i}"));
        }

        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, CancellationToken.None);
        var folder = new FolderView(snapshot, "Folder", CancellationToken.None);
        var drives = new FolderView("Drives", new Tile("Drive", BrowseLocation, @"C:\"));
        var drive = new[] { 0 };
        var valid = folder.CanOpenFolders(indexes) && drives.CanOpenFolders(drive);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            valid &= folder.CanOpenFolders(indexes);
            valid &= drives.CanOpenFolders(drive);
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(bytes).IsEqualTo(0L);
    }

    /// <summary>Rejects partial, stale and non-folder selections before building any paths.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FolderMenuEligibility()
    {
        const int FileRow = 2;
        const int ReturnRow = 3;
        var view = new FolderView(
            "Results",
            new("Drive", BrowseLocation, @"C:\"),
            new("Folder", BrowseLocation, @"C:\Reports"),
            new("Result", "file", @"C:\Report.txt"),
            new("Return to drives", BrowseLocation, string.Empty));
        await Assert.That(view.CanOpenFolders([0, 1])).IsTrue();
        await Assert.That(view.CanOpenFolders([])).IsFalse();
        await Assert.That(view.CanOpenFolders([0, FileRow])).IsFalse();
        await Assert.That(view.CanOpenFolders([ReturnRow])).IsFalse();
        await Assert.That(view.CanOpenFolders([-1])).IsFalse();
        await Assert.That(view.CanOpenFolders([view.Count])).IsFalse();
        await Assert.That(view.CanOpenFolders(new int[ExplorerTabs.TabLimit])).IsTrue();
        await Assert.That(view.CanOpenFolders(new int[ExplorerTabs.TabLimit + 1])).IsFalse();
    }
}
