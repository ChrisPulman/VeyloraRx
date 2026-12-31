// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Tests bounded directory metadata snapshots and index filtering.</summary>
public class FolderSnapshotTests
{
    /// <summary>Reads immediate metadata without opening file contents.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadsMetadataAndImmediateChildren()
    {
        using var folder = new TestDirectory();
        const string Skipped = "z.folder";
        var directory = Path.Combine(folder.Path, Skipped);
        _ = Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "nested.txt"), "not included");
        var file = Path.Combine(folder.Path, "a.txt");
        byte[] contents = [1, 0, 1];
        await File.WriteAllBytesAsync(file, contents);
        var timestamp = new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, timestamp);
        var attributes = File.GetAttributes(file);
        await using var locked = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var snapshot = FolderSnapshot.Read(Path.Combine(folder.Path, "."), FolderOrder.Name, CancellationToken.None);
        var visible = FolderSnapshot.Read(folder.Path, FolderOrder.Name, true, 1, static name => name == Skipped, CancellationToken.None);
        await Assert.That(visible.Count).IsEqualTo(1);
        await Assert.That(visible.Truncated).IsFalse();
        await Assert.That(visible[0].Name).IsEqualTo(Path.GetFileName(file));
        await Assert.That(snapshot.Directory).IsEqualTo(folder.Path);
        await Assert.That(snapshot.Order).IsEqualTo(FolderOrder.Name);
        const int expectedEntries = 2;
        await Assert.That(snapshot.Count).IsEqualTo(expectedEntries);
        await Assert.That(snapshot.Truncated).IsFalse();
        await Assert.That(snapshot[0].Name).IsEqualTo("z.folder");
        await Assert.That(snapshot[0].IsDirectory).IsTrue();
        await Assert.That(snapshot[0].Size).IsEqualTo(0L);
        await Assert.That(snapshot[1]).IsEqualTo(new("a.txt", false, contents.LongLength, timestamp.Ticks) { Attributes = attributes });
        await Assert.That(snapshot.Attributes).IsEqualTo(attributes | File.GetAttributes(directory));
        await Assert.That(() => snapshot[-1]).Throws<IndexOutOfRangeException>();
        await Assert.That(() => snapshot[snapshot.Count]).Throws<IndexOutOfRangeException>();
    }

    /// <summary>Applies each ordering, folder grouping, and stable name tie breaks.</summary>
    /// <param name="order">The ordering under test.</param>
    /// <param name="expected">The expected file names.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(FolderOrder.Name, "archive.tar.ZIP,b.txt,new.txt,plain,small.zip")]
    [Arguments(FolderOrder.Modified, "new.txt,archive.tar.ZIP,b.txt,plain,small.zip")]
    [Arguments(FolderOrder.Size, "b.txt,archive.tar.ZIP,new.txt,plain,small.zip")]
    [Arguments(FolderOrder.Type, "plain,b.txt,new.txt,archive.tar.ZIP,small.zip")]
    public async Task OrdersEntries(FolderOrder order, string expected)
    {
        using var folder = new TestDirectory();
        var timestamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const int ordinarySize = 2;
        const int largeSize = 8;
        const int folderCount = 2;
        string[] names = ["small.zip", "new.txt", "plain", "b.txt", "archive.tar.ZIP"];
        foreach (var name in names)
        {
            var path = Path.Combine(folder.Path, name);
            await File.WriteAllBytesAsync(path, new byte[name == "b.txt" ? largeSize : ordinarySize]);
            File.SetLastWriteTimeUtc(path, name == "new.txt" ? timestamp.AddDays(1) : timestamp);
        }

        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "z-folder"));
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "a-folder"));
        var snapshot = FolderSnapshot.Read(folder.Path, order, CancellationToken.None);
        await Assert.That(snapshot[0].IsDirectory).IsTrue();
        await Assert.That(snapshot[1].IsDirectory).IsTrue();
        var actual = new string[names.Length];
        for (var index = 0; index < actual.Length; index++)
        {
            actual[index] = snapshot[index + folderCount].Name;
        }

        await Assert.That(string.Join(',', actual)).IsEqualTo(expected);
    }

    /// <summary>Exercises sort partitioning and equality comparisons for each ordering.</summary>
    /// <param name="order">The ordering under test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(FolderOrder.Name)]
    [Arguments(FolderOrder.Modified)]
    [Arguments(FolderOrder.Size)]
    [Arguments(FolderOrder.Type)]
    public async Task OrdersLargerEqualMetadataGroups(FolderOrder order)
    {
        using var folder = new TestDirectory();
        const int count = 64;
        var timestamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var index = count - 1; index >= 0; index--)
        {
            var path = Path.Combine(folder.Path, $"item-{index:D2}.txt");
            await File.WriteAllBytesAsync(path, []);
            File.SetLastWriteTimeUtc(path, timestamp);
        }

        var snapshot = FolderSnapshot.Read(folder.Path, order, CancellationToken.None);
        await Assert.That(snapshot.Count).IsEqualTo(count);
        for (var index = 0; index < count; index++)
        {
            await Assert.That(snapshot[index].Name).IsEqualTo($"item-{index:D2}.txt");
        }
    }

    /// <summary>Uses ordinal tie breaks for names that differ only in case on case-sensitive volumes.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task BreaksCaseInsensitiveNameTiesDeterministically()
    {
        var comparer = new FolderSnapshot.ItemComparer(FolderOrder.Name);
        var upper = new FolderItem("CASE.txt", false, 0, 0);
        var lower = new FolderItem("case.txt", false, 0, 0);
        await Assert.That(comparer.Compare(upper, lower)).IsLessThan(0);
        await Assert.That(comparer.Compare(lower, upper)).IsGreaterThan(0);
        await Assert.That(comparer.Compare(lower, lower)).IsEqualTo(0);
    }

    /// <summary>Skips hidden and system entries unless explicitly requested.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task VisibilityIsExplicit()
    {
        using var folder = new TestDirectory();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "visible.txt"), string.Empty);
        var hidden = Path.Combine(folder.Path, "hidden.txt");
        await File.WriteAllTextAsync(hidden, string.Empty);
        File.SetAttributes(hidden, FileAttributes.Hidden);
        var system = Path.Combine(folder.Path, "system.txt");
        await File.WriteAllTextAsync(system, string.Empty);
        File.SetAttributes(system, FileAttributes.System);
        await Assert.That(FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None).Count).IsEqualTo(1);
        const int allEntryCount = 3;
        await Assert.That(FolderSnapshot.Read(folder.Path, FolderOrder.Name, true, FolderSnapshot.DefaultLimit, CancellationToken.None).Count).IsEqualTo(allEntryCount);
    }

    /// <summary>Distinguishes exact limits, omitted visible entries and empty snapshots.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task BoundsEntriesAndHandlesEmptyDirectories()
    {
        using var folder = new TestDirectory();
        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, 1, CancellationToken.None);
        await Assert.That(snapshot.Count).IsEqualTo(0);
        await Assert.That(snapshot.Truncated).IsFalse();
        await Assert.That(snapshot.Match("anything", CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(snapshot.Filter("anything").Length).IsEqualTo(0);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "first"), string.Empty);
        snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, 1, CancellationToken.None);
        await Assert.That(snapshot.Count).IsEqualTo(1);
        await Assert.That(snapshot.Truncated).IsFalse();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "second"), string.Empty);
        snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, 1, CancellationToken.None);
        await Assert.That(snapshot.Count).IsEqualTo(1);
        await Assert.That(snapshot.Truncated).IsTrue();
    }

    /// <summary>Keeps selected paths in their own groups and filters in display order.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReverseMixedSelection()
    {
        using var folder = new TestDirectory();
        foreach (var name in new[] { "alpha", "beta", "gamma" })
        {
            _ = Directory.CreateDirectory(Path.Combine(folder.Path, name));
            await File.WriteAllTextAsync(Path.Combine(folder.Path, $"{name}.txt"), string.Empty);
        }

        var source = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        var reverse = source.Reorder(FolderOrder.Name, true, CancellationToken.None);
        int[] rows = [0, 1, 3, 5];
        await Assert.That(reverse.TryReverseSelection(source, rows)).IsTrue();
        await Assert.That(string.Join(',', rows)).IsEqualTo("1,2,3,5");
        await Assert.That(source.TryReverseSelection(reverse, rows)).IsTrue();
        await Assert.That(reverse.TryReverseSelection(reverse, rows)).IsFalse();
        await Assert.That(string.Join(',', rows)).IsEqualTo("0,1,3,5");
        var files = reverse.Match("alpha", static item => !item.IsDirectory, CancellationToken.None);
        await Assert.That(files.Count).IsEqualTo(1);
        await Assert.That(reverse[files[0]].Name).IsEqualTo("alpha.txt");
    }

    /// <summary>Filters literal case-insensitive substrings while preserving snapshot indexes.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task FiltersIndexesWithoutChangingSnapshot()
    {
        using var folder = new TestDirectory();
        string[] names = ["z.TXT", "Alpha.txt", "middle.bin", "literal[1]"];
        foreach (var name in names)
        {
            await File.WriteAllTextAsync(Path.Combine(folder.Path, name), string.Empty);
        }

        var snapshot = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        await Assert.That(string.Join(',', snapshot.Filter("TXT"))).IsEqualTo("0,3");
        await Assert.That(string.Join(',', snapshot.Filter(string.Empty))).IsEqualTo("0,1,2,3");
        const string MissingQuery = "missing";
        await Assert.That(snapshot.Filter(MissingQuery).Length).IsEqualTo(0);
        await Assert.That(snapshot.Filter("[1]")[0]).IsEqualTo(1);
        await Assert.That(snapshot.Count).IsEqualTo(names.Length);
        await Assert.That(() => snapshot.Filter(null!)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => snapshot.Filter("x", cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => snapshot.Match(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => snapshot.Match(string.Empty, cancellation.Token)).Throws<OperationCanceledException>();
        var reversed = snapshot.Reorder(snapshot.Order, true, CancellationToken.None);
        foreach (var source in new[] { snapshot, reversed })
        {
            foreach (var query in new[] { string.Empty, MissingQuery, "[1]", "TxT" })
            {
                var expected = source.Filter(query);
                var matches = source.Match(query, CancellationToken.None);
                await Assert.That(matches.Count).IsEqualTo(expected.Length);
                for (var index = 0; index < expected.Length; index++)
                {
                    await Assert.That(matches[index]).IsEqualTo(expected[index]);
                }
            }
        }
    }

    /// <summary>Retains ranges and sparse rows after scratch storage is reused.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task OwnsLogicalRowsAcrossOffsetBoundary()
    {
        const int Start = 11;
        const int Last = Start + ushort.MaxValue;
        int[][] cases = [[], [Start], [Start, Start + 1], [Start, Start + 1, Last], [Start, Last + 1]];
        foreach (var expected in cases)
        {
            var scratch = (int[])expected.Clone();
            var matches = new FolderMatches(scratch);
            Array.Clear(scratch);
            await Assert.That(matches.Count).IsEqualTo(expected.Length);
            await Assert.That(() => matches[-1]).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => matches[matches.Count]).Throws<ArgumentOutOfRangeException>();
            for (var index = 0; index < matches.Count; index++)
            {
                await Assert.That(matches[index]).IsEqualTo(expected[index]);
            }
        }
    }

    /// <summary>Rejects invalid settings and propagates directory and cancellation failures.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RejectsInvalidRequests()
    {
        using var folder = new TestDirectory();
        await Assert.That(() => FolderSnapshot.Read(folder.Path, (FolderOrder)(-1), CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        const FolderOrder invalidOrder = (FolderOrder)4;
        await Assert.That(() => FolderSnapshot.Read(folder.Path, invalidOrder, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, FolderSnapshot.DefaultLimit + 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => FolderSnapshot.Read(null!, FolderOrder.Name, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => FolderSnapshot.Read(string.Empty, FolderOrder.Name, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => FolderSnapshot.Read(Path.Combine(folder.Path, "missing"), FolderOrder.Name, CancellationToken.None)).Throws<DirectoryNotFoundException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => FolderSnapshot.Read(folder.Path, FolderOrder.Name, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Owns an isolated temporary directory for one test.</summary>
    private sealed class TestDirectory : IDisposable
    {
        /// <summary>Initializes a new instance of the <see cref="TestDirectory"/> class.</summary>
        public TestDirectory() => _ = Directory.CreateDirectory(Path);

        /// <summary>Gets the temporary directory path.</summary>
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);
    }
}
