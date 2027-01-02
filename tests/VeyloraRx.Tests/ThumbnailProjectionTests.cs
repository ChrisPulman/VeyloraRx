// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks thumbnail refresh against the actual filtered folder projection.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Failed notification delivery must not latch all future icon updates.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task RetriesIconNotificationAfterPanelLoss()
    {
        var trace = await SessionTrace(CheckIconDelivery);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Limits shared folder images to actual directory entries in the current snapshot.</summary>
    /// <returns>Filtered and virtual row assertions.</returns>
    [Test]
    public async Task StockImagesFollowVisibleFolders()
    {
        using var root = new SessionRoot();
        _ = Directory.CreateDirectory(Path.Join(root.Path, "folder.txt"));
        await File.WriteAllTextAsync(Path.Join(root.Path, "notes.txt"), "notes", CancellationToken.None);
        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, CancellationToken.None);
        var view = new FolderView(snapshot, string.Empty, CancellationToken.None);
        await Assert.That(view.IsOrdinaryFolder(0)).IsTrue();
        await Assert.That(view.IsOrdinaryFolder(1)).IsFalse();
        await Assert.That(view.IsOrdinaryFolder(-1)).IsFalse();
        var filtered = new FolderView(snapshot, "notes", CancellationToken.None);
        await Assert.That(filtered.IsOrdinaryFolder(0)).IsFalse();
        await Assert.That(new FolderView("Drives").IsOrdinaryFolder(0)).IsFalse();
    }

    /// <summary>Uses the displayed file metadata across a filter, a reorder and a same-path edit.</summary>
    /// <param name="imageName">Name of the snapshot entry to track.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("B.png")]
    [Arguments("B.MP4")]
    [Arguments("B.mp3")]
    [Arguments("B.PDF")]
    [Arguments("B.docx")]
    [Arguments("B.NEF")]
    public async Task ThumbnailFollowsVisibleFile(string imageName)
    {
        const int Preview = 48;
        const int Small = 24;
        const int Iterations = 1024;
        using var root = new SessionRoot();
        var path = Path.Combine(root.Path, imageName);
        await File.WriteAllTextAsync(Path.Combine(root.Path, "A.txt"), "document", CancellationToken.None);
        await File.WriteAllTextAsync(path, "first", CancellationToken.None);
        var token = CancellationToken.None;
        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var normal = new FolderView(snapshot, string.Empty, token);
        var filtered = new FolderView(snapshot, imageName, token);
        var reverse = new FolderView(snapshot.Reorder(FolderOrder.Name, true, token), string.Empty, token);
        var expected = (File.GetLastWriteTimeUtc(path).Ticks, new FileInfo(path).Length);
        await Assert.That(normal.ImageVersion(1, Preview)).IsEqualTo(expected);
        await Assert.That(filtered.ImageVersion(0, Preview)).IsEqualTo(expected);
        await Assert.That(reverse.ImageVersion(0, Preview)).IsEqualTo(expected);
        await Assert.That(normal.ImageVersion(0, Preview)).IsEqualTo((0L, 0L));
        await Assert.That(normal.ImageVersion(1, Small)).IsEqualTo((0L, 0L));
        await Assert.That(normal.ImageVersion(-1, Preview)).IsEqualTo((0L, 0L));
        await Assert.That(new FolderView("Search").ImageVersion(0, Preview)).IsEqualTo((0L, 0L));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var same = true;
        for (var i = 0; i < Iterations; i++)
        {
            same &= filtered.ImageVersion(0, Preview) == expected;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(same).IsTrue();
        await File.AppendAllTextAsync(path, " update", CancellationToken.None);
        File.SetLastWriteTimeUtc(path, new(expected.Ticks, DateTimeKind.Utc));
        var updated = new FolderView(FolderSnapshot.Read(root.Path, FolderOrder.Name, token), imageName, token);
        await Assert.That(updated.ImageVersion(0, Preview).Size).IsGreaterThan(expected.Length);
        await Assert.That(filtered.ImageVersion(0, Preview)).IsEqualTo(expected);
    }

    /// <summary>Posts to a temporary panel before and after disposal.</summary>
    /// <returns>Notification state before creation, during coalescing and after teardown.</returns>
    private static List<string> CheckIconDelivery()
    {
        var posted = 0;
        Desktop.PostIcons(0, ref posted);
        List<string> trace = [(posted == 0).ToString()];
        nint expired;
        using (var fixture = new RoutingFixture())
        {
            expired = fixture.Host.Panel;
            Desktop.PostIcons(expired, ref posted);
            Desktop.PostIcons(expired, ref posted);
        }

        trace.Add((posted == 1).ToString());
        posted = 0;
        Desktop.PostIcons(expired, ref posted);
        trace.Add((posted == 0).ToString());
        return trace;
    }
}
