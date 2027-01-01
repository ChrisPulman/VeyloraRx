// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Shelf;

/// <summary>Immutable mapping from filtered rows to logical snapshot indexes.</summary>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
public readonly record struct FolderMatches
{
    /// <summary>First logical row in a contiguous or narrow range.</summary>
    private readonly int _start;

    /// <summary>Owned relative offsets when the entire range fits in sixteen bits.</summary>
    private readonly ushort[]? _offsets;

    /// <summary>Owned logical indexes for widely separated matches.</summary>
    private readonly int[]? _indexes;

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

        if (distance > ushort.MaxValue)
        {
            _indexes = rows.ToArray();
            return;
        }

        _offsets = new ushort[Count];
        for (var index = 0; index < rows.Length; index++)
        {
            _offsets[index] = (ushort)(rows[index] - _start);
        }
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
            if (_indexes is not null)
            {
                return _indexes[index];
            }

            return _start + (_offsets is null ? index : _offsets[index]);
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

        if (_indexes is not null)
        {
            var index = Array.BinarySearch(_indexes, logicalIndex);
            return index >= 0 ? index : -1;
        }

        var offset = (long)logicalIndex - _start;
        if (_offsets is null)
        {
            return (ulong)offset < (uint)Count ? (int)offset : -1;
        }

        if ((ulong)offset > ushort.MaxValue)
        {
            return -1;
        }

        var result = Array.BinarySearch(_offsets, (ushort)offset);
        return result >= 0 ? result : -1;
    }
}
