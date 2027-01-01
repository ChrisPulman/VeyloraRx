// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks sparse selection identity when folder projections change.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Fixture filename for Alpha.</summary>
    private const string SparseAlpha = "Alpha.txt";

    /// <summary>Fixture filename for Bravo.</summary>
    private const string SparseBravo = "Bravo.txt";

    /// <summary>Fixture filename for Charlie.</summary>
    private const string SparseCharlie = "Charlie.txt";

    /// <summary>Fixture filename for Zulu.</summary>
    private const string SparseZulu = "Zulu.txt";

    /// <summary>Preserves selected files in a filtered descending name view after insertion.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FilteredDescendingNameSelectionSurvivesInsertion()
    {
        using var fixture = new SessionRoot();
        var token = CancellationToken.None;
        foreach (var name in new[] { SparseAlpha, SparseBravo, SparseZulu, "Other.bin" })
        {
            await File.WriteAllTextAsync(Path.Join(fixture.Path, name), string.Empty, token);
        }

        var snapshot = FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token).Reorder(FolderOrder.Name, true, token);
        var previous = new FolderView(snapshot, ".txt", token);
        int[] rows = [FindSparseRow(previous, SparseZulu), FindSparseRow(previous, SparseAlpha)];
        await File.WriteAllTextAsync(Path.Join(fixture.Path, "Yankee.txt"), string.Empty, token);
        snapshot = FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token).Reorder(FolderOrder.Name, true, token);
        var current = new FolderView(snapshot, ".txt", token);

        var count = current.Remap(previous, rows, rows.Length, new());
        await Assert.That(count).IsEqualTo(rows.Length);
        await Assert.That(string.Join(",", rows)).IsEqualTo("0,3");
        await Assert.That(current.Row(rows[0]).Title).IsEqualTo(SparseZulu);
        await Assert.That(current.Row(rows[1]).Title).IsEqualTo(SparseAlpha);
    }

    /// <summary>Remaps a sparse batch across insertion, removal, filtering and a different descending sort.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SparseSelectionSurvivesFilteredDescendingRefresh()
    {
        using var fixture = new SessionRoot();
        var token = CancellationToken.None;
        const int Total = 128;
        for (var index = 0; index < Total; index++)
        {
            await File.WriteAllTextAsync(Path.Join(fixture.Path, $"Item{index:D3}.txt"), string.Empty, token);
        }

        await File.WriteAllTextAsync(Path.Join(fixture.Path, "Other.bin"), string.Empty, token);
        var previous = new FolderView(FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token), ".txt", token);
        int[] rows = [FindSparseRow(previous, "Item010.txt"), FindSparseRow(previous, "Item070.txt"), FindSparseRow(previous, "Item120.txt")];
        File.Move(Path.Join(fixture.Path, "Item070.txt"), Path.Join(fixture.Path, "Item070.bin"));
        await File.WriteAllTextAsync(Path.Join(fixture.Path, "Item005a.txt"), string.Empty, token);
        var snapshot = FolderSnapshot.Read(fixture.Path, FolderOrder.Type, token).Reorder(FolderOrder.Type, true, token);
        var current = new FolderView(snapshot, ".txt", token);
        var keys = new HashSet<(string, bool)>();

        await Assert.That(previous.Count).IsEqualTo(Total);
        await Assert.That(current.Count).IsEqualTo(Total);
        var count = current.Remap(previous, rows, rows.Length, keys);
        await Assert.That(count).IsEqualTo(rows.Length - 1);
        await Assert.That(current.Row(rows[0]).Title).IsEqualTo("Item120.txt");
        await Assert.That(current.Row(rows[1]).Title).IsEqualTo("Item010.txt");
        await Assert.That(rows[0] < rows[1]).IsTrue();
        await Assert.That(keys.Count).IsEqualTo(0);
    }

    /// <summary>Follows a confirmed rename that changes the selected file's position.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SparseSelectionFollowsRename()
    {
        using var fixture = new SessionRoot();
        var token = CancellationToken.None;
        foreach (var name in new[] { SparseAlpha, SparseBravo, SparseCharlie, "Delta.txt" })
        {
            await File.WriteAllTextAsync(Path.Join(fixture.Path, name), string.Empty, token);
        }

        var previous = new FolderView(FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token), string.Empty, token);
        int[] rows = [FindSparseRow(previous, SparseAlpha), FindSparseRow(previous, SparseCharlie)];
        previous.FollowRename(Path.Join(fixture.Path, SparseAlpha), SparseZulu);
        File.Move(Path.Join(fixture.Path, SparseAlpha), Path.Join(fixture.Path, SparseZulu));
        var current = new FolderView(FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token), string.Empty, token);

        var count = current.Remap(previous, rows, rows.Length, new());
        await Assert.That(count).IsEqualTo(rows.Length);
        await Assert.That(current.Row(rows[0]).Title).IsEqualTo(SparseCharlie);
        await Assert.That(current.Row(rows[1]).Title).IsEqualTo(SparseZulu);
        await Assert.That(string.Join(",", rows)).IsEqualTo("1,3");
    }

    /// <summary>Remaps a single file when size or modification order moves it.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleSelectionFollowsSizeAndModifiedOrder()
    {
        foreach (var order in new[] { FolderOrder.Size, FolderOrder.Modified })
        {
            using var fixture = new SessionRoot();
            var token = CancellationToken.None;
            var alpha = Path.Join(fixture.Path, SparseAlpha);
            var bravo = Path.Join(fixture.Path, SparseBravo);
            await File.WriteAllTextAsync(alpha, "a", token);
            await File.WriteAllTextAsync(bravo, "longer", token);
            File.SetLastWriteTimeUtc(alpha, DateTime.UnixEpoch);
            File.SetLastWriteTimeUtc(bravo, DateTime.UnixEpoch.AddDays(1));
            var snapshot = FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token);
            var previous = new FolderView(snapshot, string.Empty, token);
            var current = new FolderView(snapshot.Reorder(order, false, token), string.Empty, token);
            int[] rows = [FindSparseRow(previous, SparseAlpha)];

            var count = current.Remap(previous, rows, 1, new());
            await Assert.That(count).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(1);
            await Assert.That(current.Row(rows[0]).Title).IsEqualTo(SparseAlpha);
        }
    }

    /// <summary>Finds the visible row for an exact filename in a small test projection.</summary>
    /// <param name="view">Folder projection.</param>
    /// <param name="name">Expected filename.</param>
    /// <returns>Visible row, or minus one when absent.</returns>
    private static int FindSparseRow(FolderView view, string name)
    {
        for (var index = 0; index < view.Count; index++)
        {
            if (view.Row(index).Title == name)
            {
                return index;
            }
        }

        return -1;
    }
}
