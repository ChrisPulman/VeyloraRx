// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Tests immutable in-memory ordering and identity filtering.</summary>
public class FolderSnapshotReorderTests
{
    /// <summary>Exercises every ordering transition after the source directory has disappeared.</summary>
    /// <param name="initialOrder">The starting ordering.</param>
    /// <param name="initialDescending">The starting direction.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(FolderOrder.Name, false)]
    [Arguments(FolderOrder.Name, true)]
    [Arguments(FolderOrder.Modified, false)]
    [Arguments(FolderOrder.Modified, true)]
    [Arguments(FolderOrder.Size, false)]
    [Arguments(FolderOrder.Size, true)]
    [Arguments(FolderOrder.Type, false)]
    [Arguments(FolderOrder.Type, true)]
    public async Task ReordersRetainedMetadataWithoutDiskAccess(FolderOrder initialOrder, bool initialDescending)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(path);
        FolderSnapshot snapshot;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(path, "a-folder"));
            _ = Directory.CreateDirectory(Path.Combine(path, "z-folder"));
            await File.WriteAllTextAsync(Path.Combine(path, "a.txt"), "a");
            await File.WriteAllTextAsync(Path.Combine(path, "z.bin"), "longer");
            snapshot = FolderSnapshot.Read(path, FolderOrder.Name, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(path, true);
        }

        var initial = snapshot.Reorder(initialOrder, initialDescending, CancellationToken.None);
        foreach (var order in Enum.GetValues<FolderOrder>())
        {
            foreach (var descending in new[] { false, true })
            {
                var sorted = initial.Reorder(order, descending, CancellationToken.None);
                await Assert.That(sorted.Order).IsEqualTo(order);
                await Assert.That(sorted.Descending).IsEqualTo(descending);
                await Assert.That(sorted.Directory).IsEqualTo(path);
                await Assert.That(sorted.Truncated).IsFalse();
                await Assert.That(sorted.Count).IsEqualTo(snapshot.Count);
                await Assert.That(ReferenceEquals(initial, sorted)).IsEqualTo(initialOrder == order && initialDescending == descending);
                var comparer = new FolderSnapshot.ItemComparer(order);
                for (var index = 1; index < sorted.Count; index++)
                {
                    var previous = sorted[index - 1];
                    var current = sorted[index];
                    var comparison = comparer.Compare(previous, current);
                    if (descending && previous.IsDirectory == current.IsDirectory)
                    {
                        comparison = -comparison;
                    }

                    await Assert.That(comparison).IsLessThanOrEqualTo(0);
                }

                await Assert.That(string.Join(',', sorted.Filter(string.Empty))).IsEqualTo("0,1,2,3");
            }
        }

        await CheckReverse(initial);
        await Assert.That(snapshot[0].Name).IsEqualTo("a-folder");
        await Assert.That(snapshot[2].Name).IsEqualTo("a.txt");
        await Assert.That(snapshot.Descending).IsFalse();
    }

    /// <summary>Handles groups that contain no files, no folders, or no items and retains truncation.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReordersEmptyAndSingleGroupSnapshots()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(path);
        try
        {
            var empty = FolderSnapshot.Read(path, FolderOrder.Name, CancellationToken.None);
            await Assert.That(() => empty.Reorder((FolderOrder)(-1), false, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            const FolderOrder invalid = (FolderOrder)4;
            await Assert.That(() => empty.Reorder(invalid, false, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.That(() => empty.Reorder(empty.Order, false, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(empty.Reorder(FolderOrder.Size, true, CancellationToken.None).Count).IsEqualTo(0);
            await File.WriteAllTextAsync(Path.Combine(path, "a"), string.Empty);
            await File.WriteAllTextAsync(Path.Combine(path, "z"), string.Empty);
            var files = FolderSnapshot.Read(path, FolderOrder.Name, false, 1, CancellationToken.None);
            await Assert.That(files.Reorder(FolderOrder.Name, true, CancellationToken.None).Truncated).IsTrue();
            File.Delete(Path.Combine(path, "a"));
            File.Delete(Path.Combine(path, "z"));
            _ = Directory.CreateDirectory(Path.Combine(path, "a"));
            _ = Directory.CreateDirectory(Path.Combine(path, "z"));
            var folders = FolderSnapshot.Read(path, FolderOrder.Name, CancellationToken.None);
            await Assert.That(folders.Reorder(FolderOrder.Name, true, CancellationToken.None)[0].Name).IsEqualTo("z");
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }

    /// <summary>Confirms paired views preserve identity and index bounds.</summary>
    /// <param name="initial">Retained metadata in either direction.</param>
    /// <returns>Direction assertions.</returns>
    private static async Task CheckReverse(FolderSnapshot initial)
    {
        var reverse = initial.Reorder(initial.Order, !initial.Descending, CancellationToken.None);
        await Assert.That(ReferenceEquals(initial, reverse.Reorder(initial.Order, initial.Descending, CancellationToken.None))).IsTrue();
        await Assert.That(ReferenceEquals(reverse, initial.Reorder(initial.Order, !initial.Descending, CancellationToken.None))).IsTrue();
        await Assert.That(() => reverse[-1]).Throws<IndexOutOfRangeException>();
        await Assert.That(() => reverse[reverse.Count]).Throws<IndexOutOfRangeException>();
    }
}
