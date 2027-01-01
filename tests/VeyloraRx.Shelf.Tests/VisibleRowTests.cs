// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Checks identity resolution in filtered and reversed projections.</summary>
public sealed class VisibleRowTests
{
    /// <summary>Requires exact case, kind and visibility for every sort key.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MatchesOnlyVisibleIdentities()
    {
        var root = Directory.CreateTempSubdirectory();
        var token = CancellationToken.None;
        try
        {
            _ = root.CreateSubdirectory("keep-a");
            _ = root.CreateSubdirectory("keep-b");
            await File.WriteAllTextAsync(Path.Join(root.FullName, "keep-Z.txt"), "text", token);
            await File.WriteAllTextAsync(Path.Join(root.FullName, "hide.txt"), "hidden", token);
            await File.WriteAllTextAsync(Path.Join(root.FullName, "keep-A.zip"), "archive", token);
            var source = FolderSnapshot.Read(root.FullName, FolderOrder.Name, token);
            foreach (var order in Enum.GetValues<FolderOrder>())
            {
                var snapshot = source.Reorder(order, true, token);
                var matches = snapshot.Match("keep", token);
                for (var row = 0; row < matches.Count; row++)
                {
                    var item = snapshot[matches[row]];
                    await Assert.That(snapshot.FindVisibleRow(matches, item.Name, item.IsDirectory)).IsEqualTo(row);
                    await Assert.That(snapshot.FindVisibleRow(matches, item.Name, !item.IsDirectory)).IsEqualTo(-1);
                }

                await Assert.That(snapshot.FindVisibleRow(matches, "keep-z.txt", false)).IsEqualTo(-1);
                await Assert.That(snapshot.FindVisibleRow(matches, "hide.txt", false)).IsEqualTo(-1);
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
