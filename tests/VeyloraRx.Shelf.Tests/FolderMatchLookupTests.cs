// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Tests lookup of filtered rows by logical snapshot index.</summary>
public class FolderMatchLookupTests
{
    /// <summary>Checks contiguous and both sparse representations against a linear reference.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task FindsProjectedRows()
    {
        const int Start = 10;
        const int Last = 2;
        const int Boundary = Start + ushort.MaxValue;
        int[][] projections = [[], [Start, Start + 1, Start + Last], [Start, Start + Last, Boundary], [Start, Boundary, Boundary + 1]];
        foreach (var rows in projections)
        {
            var matches = new FolderMatches(rows);
            foreach (var index in new[] { -1, Start - 1, Start, Start + 1, Start + Last, Boundary, Boundary + 1, int.MaxValue })
            {
                await Assert.That(matches.IndexOf(index)).IsEqualTo(Array.IndexOf(rows, index));
            }
        }

        var all = new FolderMatches(Last + 1);
        await Assert.That(all.IndexOf(Last)).IsEqualTo(Last);
        await Assert.That(all.IndexOf(Last + 1)).IsEqualTo(-1);
    }
}
