// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace VeyloraRx.Shelf;

/// <summary>Immutable mapping from filtered rows to logical snapshot indexes.</summary>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
public readonly record struct FolderMatches
{
    /// <summary>Number of logical positions represented by one sorted offset range.</summary>
    private const int Band = ushort.MaxValue + 1;

    /// <summary>First logical row in the projection.</summary>
    private readonly int _start;

    /// <summary>Low words of relative offsets in up to two sorted ranges.</summary>
    private readonly ushort[]? _offsets;

    /// <summary>First visible row at least one band beyond the start, or Count.</summary>
    private readonly int _split;

    /// <summary>Initializes a new instance of the <see cref="FolderMatches"/> struct.</summary>
    /// <param name="count">Snapshot size.</param>
    internal FolderMatches(int count) => Count = count;

    /// <summary>Initializes a new instance of the <see cref="FolderMatches"/> struct.</summary>
    /// <param name="rows">Logical indexes in display order.</param>
    internal FolderMatches(ReadOnlySpan<int> rows)
    {
        Count = rows.Length;
        if (rows.IsEmpty)
        {
            return;
        }

        _start = rows[0];
        var distance = rows[^1] - _start;
        if (distance == Count - 1)
        {
            return;
        }

        // A 100,000-row snapshot spans at most two bands. Never silently wrap a larger input.
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(distance, Band + Band);
        _split = Count;
        if (distance >= Band)
        {
            var boundary = rows.BinarySearch(_start + Band);
            _split = boundary < 0 ? ~boundary : boundary;
        }

        _offsets = new ushort[Count];
        Pack(rows, _offsets, _start);
    }

    /// <summary>Gets the number of matching entries.</summary>
    public int Count { get; }

    /// <summary>Gets the snapshot index of a visible row.</summary>
    /// <param name="index">Zero-based filtered row.</param>
    /// <returns>Logical index in the original snapshot.</returns>
    public int this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count);
            if (_offsets is null)
            {
                return _start + index;
            }

            // A negative difference selects the lower band, with no per-row branch.
            const int SignBit = 31;
            return _start + (~((index - _split) >> SignBit) & Band) + _offsets[index];
        }
    }

    /// <summary>Finds the filtered row for a logical snapshot index.</summary>
    /// <param name="logicalIndex">Index in the original snapshot.</param>
    /// <returns>The filtered row, or -1 when it is absent.</returns>
    internal int IndexOf(int logicalIndex)
    {
        if (logicalIndex < 0)
        {
            return -1;
        }

        var offset = (long)logicalIndex - _start;
        if (_offsets is null)
        {
            return (ulong)offset < (uint)Count ? (int)offset : -1;
        }

        if ((ulong)offset >= Band + Band)
        {
            return -1;
        }

        var result = offset < Band
            ? Array.BinarySearch(_offsets, 0, _split, (ushort)offset)
            : Array.BinarySearch(_offsets, _split, Count - _split, (ushort)(offset - Band));
        return result >= 0 ? result : -1;
    }

    /// <summary>Stores low words in native vector batches followed by a scalar tail.</summary>
    /// <param name="rows">Strictly increasing logical rows.</param>
    /// <param name="offsets">Owned offset buffer.</param>
    /// <param name="start">First logical row.</param>
    private static void Pack(ReadOnlySpan<int> rows, Span<ushort> offsets, int start)
    {
        var index = 0;
        var origin = new Vector<int>(start);
        for (; index <= rows.Length - Vector<ushort>.Count; index += Vector<ushort>.Count)
        {
            var first = new Vector<int>(rows[index..]) - origin;
            var second = new Vector<int>(rows[(index + Vector<int>.Count)..]) - origin;
            Vector.AsVectorUInt16(Vector.Narrow(first, second)).CopyTo(offsets[index..]);
        }

        for (; index < rows.Length; index++)
        {
            offsets[index] = unchecked((ushort)(rows[index] - start));
        }
    }
}
