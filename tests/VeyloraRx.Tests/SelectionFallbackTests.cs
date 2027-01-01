// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks batch selection when binary searches cannot rely on unique, stable sort keys.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks a changed order and a rename that resolves two keys to the same file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RetainDistinctRowsAfterOrderOrRename()
    {
        const int Count = 64;
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        for (var index = 0; index < Count; index++)
        {
            await File.WriteAllTextAsync(Path.Join(root.Path, index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)), string.Empty, token);
        }

        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var previous = new FolderView(snapshot, string.Empty, token);
        var descending = new FolderView(snapshot.Reorder(FolderOrder.Size, true, token), string.Empty, token);
        int[] rows = [0, 1];
        var keys = new HashSet<(string, bool)>();
        await Assert.That(descending.Remap(previous, rows, rows.Length, keys)).IsEqualTo(rows.Length);
        await Assert.That(rows[0]).IsEqualTo(Count - rows.Length);
        await Assert.That(rows[1]).IsEqualTo(Count - 1);

        await Assert.That(previous.Remap(descending, rows, rows.Length, keys)).IsEqualTo(rows.Length);
        await Assert.That(rows[0]).IsEqualTo(0);
        await Assert.That(rows[1]).IsEqualTo(1);

        previous.FollowRename(Path.Join(root.Path, "00"), "01");
        var updated = new FolderView(snapshot, string.Empty, token);
        await Assert.That(updated.Remap(previous, rows, rows.Length, keys)).IsEqualTo(1);
        await Assert.That(rows[0]).IsEqualTo(1);
    }
}
