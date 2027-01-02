// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Tests mappings whose relative offsets extend beyond sixteen bits.</summary>
public sealed class WideFolderMatchTests
{
    /// <summary>Offset of the first matching row.</summary>
    private const int Start = 123;

    /// <summary>Distance between matches.</summary>
    private const int Stride = 2;

    /// <summary>First offset in the upper range.</summary>
    private const int Boundary = ushort.MaxValue + 1;

    /// <summary>Absent row marker.</summary>
    private const int Missing = -1;

    /// <summary>Number of alternating matches in a full snapshot.</summary>
    private static readonly int RowCount = (FolderSnapshot.DefaultLimit - Start) / Stride;

    /// <summary>Checks every forward and reverse mapping across a wide sparse projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WideSparseProjectionMapsEveryRowAndRejectsGaps()
    {
        var scratch = new int[RowCount];
        FillRows(scratch, Start);
        var matches = new FolderMatches(scratch);

        var firstForwardMismatch = Missing;
        var firstReverseMismatch = Missing;
        for (var row = 0; row < RowCount; row++)
        {
            var logicalIndex = Start + (row * Stride);
            if (firstForwardMismatch == Missing && matches[row] != logicalIndex)
            {
                firstForwardMismatch = row;
            }

            if (firstReverseMismatch == Missing && matches.IndexOf(logicalIndex) != row)
            {
                firstReverseMismatch = row;
            }
        }

        await Assert.That(matches.Count).IsEqualTo(RowCount);
        await Assert.That(firstForwardMismatch).IsEqualTo(Missing);
        await Assert.That(firstReverseMismatch).IsEqualTo(Missing);

        int[] offsets = [0, Stride, Boundary - Stride, Boundary, Boundary + Stride, (RowCount - 1) * Stride];
        foreach (var offset in offsets)
        {
            var expectedRow = offset / Stride;
            await Assert.That(matches.IndexOf(Start + offset)).IsEqualTo(expectedRow);
            await Assert.That(matches[expectedRow]).IsEqualTo(Start + offset);
        }

        int[] absent = [-1, Start - 1, Start + 1, Start + Boundary - 1, Start + Boundary + 1, Start + (RowCount * Stride), int.MaxValue];
        foreach (var logicalIndex in absent)
        {
            await Assert.That(matches.IndexOf(logicalIndex)).IsEqualTo(Missing);
        }
    }

    /// <summary>Checks that a wide projection owns its mapping after scratch storage is reused.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReusingScratchDoesNotChangeEarlierMatches()
    {
        const int NextStart = Start + 1;
        var scratch = new int[RowCount];
        FillRows(scratch, Start);
        var first = new FolderMatches(scratch);
        FillRows(scratch, NextStart);
        var second = new FolderMatches(scratch);
        Array.Clear(scratch);

        int[] rows = [0, 1, (Boundary / Stride) - 1, Boundary / Stride, (Boundary / Stride) + 1, RowCount - 1];
        foreach (var row in rows)
        {
            var firstIndex = Start + (row * Stride);
            var secondIndex = NextStart + (row * Stride);
            await Assert.That(first[row]).IsEqualTo(firstIndex);
            await Assert.That(first.IndexOf(firstIndex)).IsEqualTo(row);
            await Assert.That(first.IndexOf(secondIndex)).IsEqualTo(Missing);
            await Assert.That(second[row]).IsEqualTo(secondIndex);
            await Assert.That(second.IndexOf(secondIndex)).IsEqualTo(row);
            await Assert.That(second.IndexOf(firstIndex)).IsEqualTo(Missing);
        }
    }

    /// <summary>Checks insertion at a missing boundary and refuses unrepresentable inputs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MissingBoundaryDoesNotAliasLowRows()
    {
        var matches = new FolderMatches([Start, Start + 1, Start + Boundary + 1]);
        await Assert.That(matches.IndexOf(Start + Boundary)).IsEqualTo(Missing);
        await Assert.That(matches.IndexOf(Start + Boundary + 1)).IsEqualTo(Stride);
        await Assert.That(matches.IndexOf(Start + 1)).IsEqualTo(1);
        await Assert.That(static () => new FolderMatches([0, Boundary + Boundary])).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Fills scratch storage with increasing logical indexes separated by gaps.</summary>
    /// <param name="rows">Scratch storage to fill.</param>
    /// <param name="start">First logical index.</param>
    private static void FillRows(int[] rows, int start)
    {
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = start + (row * Stride);
        }
    }
}
