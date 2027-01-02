// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Exercises visible provider states without contacting cloud storage.</summary>
public sealed partial class FolderFeedTests
{
    /// <summary>Checks precedence, unknown flags, glyphs and text.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsStates()
    {
        const uint FullLocal = 6;
        const uint DefaultLocal = 7;
        const uint CloudOnly = 8;
        const int StandardDpi = 96;
        using var colors = new Palette("Midnight", StandardDpi, true);
        using var contrast = new Palette("HighContrast", StandardDpi, true);
        (FileAttributes Attributes, uint Transfer, uint Placeholder, SyncMark Expected)[] samples =
        [
            (0, 0, 0, SyncMark.None),
            (0, 0, FullLocal, SyncMark.None),
            (0, 0, DefaultLocal, SyncMark.None),
            (FileAttributes.Offline, 0, 0, SyncMark.Online),
            (0, 0, CloudOnly, SyncMark.Online),
            (0, 0, 0xA, SyncMark.Local),
            (SyncState.Unpinned, 0, 0, SyncMark.Local),
            (SyncState.Pinned, 0, 0, SyncMark.Pinned),
            (0, 0, 0xB, SyncMark.Pinned),
            (0, 0x01, 0, SyncMark.Pending),
            (0, 0x02, 0, SyncMark.Pending),
            (0, 0x04, 0, SyncMark.Syncing),
            (0, 0x20, 0, SyncMark.Syncing),
            (0, 0x0C, 0, SyncMark.Paused),
            (0, 0x10, 0, SyncMark.Failed),
            (0, 0x80, 0, SyncMark.Warning),
            (0, 0x100, 0, SyncMark.Excluded),
            (SyncState.Pinned, 0x14, 0, SyncMark.Failed),
        ];
        foreach (var (attributes, transfer, placeholder, expected) in samples)
        {
            var mark = SyncState.Resolve(attributes, transfer, placeholder);
            await Assert.That(mark).IsEqualTo(expected);
            var visual = SyncState.Describe(mark);
            await Assert.That(visual.Glyph.Length == 0).IsEqualTo(mark == SyncMark.None);
            await Assert.That(visual.Label.Length == 0).IsEqualTo(mark == SyncMark.None);
            await Assert.That(contrast.SyncColor(mark)).IsEqualTo(contrast.Foreground);
            colors.DrawSync(0, default, mark);
        }

        var tile = new Tile("File", "file", "target") { Sync = SyncMark.Syncing };
        colors.Result(default, tile, true);
        colors.ExplorerDetail(0, default, tile, (string.Empty, string.Empty, string.Empty), null, preview: true);
        colors.ExplorerDetail(0, default, tile, (string.Empty, string.Empty, string.Empty), null);
        var online = tile with { Remote = true, Sync = SyncMark.Online };
        colors.ExplorerDetail(0, default, online, (string.Empty, string.Empty, string.Empty), null);
        colors.ExplorerControl(new() { Id = (uint)FilePart.Cloud1 }, new("OneDrive", "\uE753", default));
        await Assert.That(Desktop.IconPath(online)).IsNull();
    }

    /// <summary>Verifies exact and nested roots, policy paths and sibling protection.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SyncRoots()
    {
        const string Root = @"C:\Work";
        Tile[] places = [new("Work", "browse", Root)];
        await Assert.That(FolderView.IsSyncLocation(Root, places)).IsTrue();
        await Assert.That(FolderView.IsSyncLocation(@"C:\work\Nested", places)).IsTrue();
        await Assert.That(FolderView.IsSyncLocation(@"C:\Work2", places)).IsFalse();
        await Assert.That(FolderView.IsSyncLocation(@"D:\Work", places)).IsFalse();
        await Assert.That(FolderView.IsSyncLocation(Root, [new("Drive", "browse", @"C:\")])).IsTrue();
        foreach (var rejected in new[] { Root, @"\\server\share", "relative" })
        {
            await Assert.That(OneDriveFolders.WithWorkFolders(places, rejected, static _ => true)).IsSameReferenceAs(places);
        }

        const string Extra = @"D:\Managed\";
        await Assert.That(OneDriveFolders.WithWorkFolders(places, Extra, static _ => false)).IsSameReferenceAs(places);
        await Assert.That(OneDriveFolders.WithWorkFolders(places, null, static _ => false)).IsSameReferenceAs(places);
        var expanded = OneDriveFolders.WithWorkFolders(places, Extra, static _ => true);
        await Assert.That(expanded[1].Title).IsEqualTo("Work Folders");
        await Assert.That(expanded[1].Target).IsEqualTo(@"D:\Managed");
    }

    /// <summary>Replaces pending and running lookups without displaying obsolete results.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task VisibleRows()
    {
        const int Capacity = 256;
        const string First = "first";
        const int ExpectedReads = 3;
        const string Latest = "latest";
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = 0;
        var reads = 0;
        var badges = new SyncBadges(() => changed.TrySetResult())
        {
            Read = path =>
            {
                _ = Interlocked.Increment(ref reads);
                if (path == First)
                {
                    _ = started.TrySetResult();
                    _ = SpinWait.SpinUntil(() => Volatile.Read(ref release) != 0, timeout);
                    return (0x10, 0);
                }

                return path == Latest ? (0x04U, 0U) : default;
            },
        };
        var initial = badges.Get(0, First, 0);
        await started.Task.WaitAsync(timeout);
        _ = badges.Get(0, First, 0);
        _ = badges.Get(1, "old", 0);
        _ = badges.Get(Capacity + 1, "unchanged", 0);
        _ = badges.Get(Capacity, Latest, 0);
        Volatile.Write(ref release, 1);
        await changed.Task.WaitAsync(timeout);
        await Assert.That(initial).IsEqualTo(SyncMark.None);
        await Assert.That(badges.Get(Capacity, Latest, 0)).IsEqualTo(SyncMark.Syncing);
        await Assert.That(reads).IsEqualTo(ExpectedReads);
        badges.Retire();
    }

    /// <summary>Exercises placeholder status and filtered projection in an owned fixture.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OfflineMetadata()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "local.txt");
        await File.WriteAllTextAsync(path, string.Empty);
        File.SetAttributes(path, FileAttributes.Offline);
        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        var view = new FolderView(snapshot, "local", CancellationToken.None);
        const int Preview = 96;
        var unbound = view.Row(0, true);
        await Assert.That(unbound.Remote).IsTrue();
        await Assert.That(Desktop.FileIconKey(unbound, Preview, true)).IsEqualTo(".txt");
        view.BindStatus([], static () => { });
        var row = view.Row(0);
        await Assert.That(row.Sync).IsEqualTo(SyncMark.Online);
        await Assert.That(row.Remote).IsTrue();
        await Assert.That(Desktop.IconPath(row)).IsNull();
        view.Badges!.Retire();
    }
}
