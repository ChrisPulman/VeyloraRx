// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("VeyloraRx.Shelf.Tests")]

namespace VeyloraRx.Shelf;

/// <summary>A bounded, immutable metadata snapshot of a directory's immediate children.</summary>
[DebuggerDisplay("{Directory,nq} (Count = {Count}, Truncated = {Truncated})")]
public sealed class FolderSnapshot
{
    /// <summary>The maximum number of retained entries.</summary>
    public static readonly int DefaultLimit = 100_000;

    /// <summary>The starting capacity for a directory with an unknown entry count.</summary>
    private const int InitialCapacity = 256;

    /// <summary>Maximum staging page size in rows, keeping each page below the large object threshold.</summary>
    private const int PageSize = 1024;

    /// <summary>Directory batch size for longer enumerations.</summary>
    private const int DirectoryBufferSize = 32_768;

    /// <summary>Cached orderings shared by snapshots.</summary>
    private static readonly ItemComparer[] Comparers = [new(FolderOrder.Name), new(FolderOrder.Modified), new(FolderOrder.Size), new(FolderOrder.Type)];

    /// <summary>Number of directories preceding the files in either ordering.</summary>
    private readonly int _directoryCount;

    /// <summary>The sorted entry metadata.</summary>
    private readonly FolderItem[] _items;

    /// <summary>Opposite view of the same immutable metadata, published once on demand.</summary>
    private FolderSnapshot? _opposite;

    /// <summary>Initializes a new instance of the <see cref="FolderSnapshot"/> class.</summary>
    /// <param name="directory">The absolute directory path.</param>
    /// <param name="order">The entry ordering.</param>
    /// <param name="items">The sorted entries.</param>
    /// <param name="directoryCount">Length of the leading directory group.</param>
    /// <param name="truncated">Whether additional entries were omitted.</param>
    /// <param name="descending">Whether the default ordering is reversed within each group.</param>
    /// <param name="attributes">Union of the enumerated attributes.</param>
    private FolderSnapshot(string directory, FolderOrder order, FolderItem[] items, int directoryCount, bool truncated, bool descending, FileAttributes attributes)
    {
        Directory = directory;
        Order = order;
        _items = items;
        _directoryCount = directoryCount;
        Truncated = truncated;
        Descending = descending;
        Attributes = attributes;
    }

    /// <summary>Gets the absolute directory path.</summary>
    public string Directory { get; }

    /// <summary>Gets the entry ordering.</summary>
    public FolderOrder Order { get; }

    /// <summary>Gets whether the default ordering is reversed within each folder/file group.</summary>
    public bool Descending { get; }

    /// <summary>Gets the number of retained entries.</summary>
    public int Count => _items.Length;

    /// <summary>Gets whether additional visible entries were omitted by the entry limit.</summary>
    public bool Truncated { get; }

    /// <summary>Gets combined attributes without a second enumeration.</summary>
    public FileAttributes Attributes { get; }

    /// <summary>Gets an entry in snapshot order.</summary>
    /// <param name="index">The zero-based entry index.</param>
    /// <returns>The entry metadata.</returns>
    public FolderItem this[int index] => _items[PhysicalIndex(index)];

    /// <summary>Reads visible entries once, retaining at most <see cref="DefaultLimit"/> items.</summary>
    /// <param name="directory">The directory to enumerate.</param>
    /// <param name="order">The entry ordering.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>The sorted metadata snapshot.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FolderSnapshot Read(string directory, FolderOrder order, CancellationToken cancellationToken) =>
        Read(directory, order, false, DefaultLimit, cancellationToken);

    /// <summary>Reads immediate children once, with explicit visibility and retention settings.</summary>
    /// <param name="directory">The directory to enumerate.</param>
    /// <param name="order">The entry ordering.</param>
    /// <param name="includeHidden">Whether hidden and system entries are included.</param>
    /// <param name="maximumItems">The entry limit, from one through <see cref="DefaultLimit"/>.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>The sorted metadata snapshot. An entry limit retains the first enumerated entries before sorting.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FolderSnapshot Read(string directory, FolderOrder order, bool includeHidden, int maximumItems, CancellationToken cancellationToken) =>
        Read(directory, order, includeHidden, maximumItems, null, cancellationToken);

    /// <summary>Enumerates a folder while omitting an active transfer entry before applying the limit.</summary>
    /// <param name="directory">Folder to enumerate.</param>
    /// <param name="order">Snapshot ordering.</param>
    /// <param name="includeHidden">Whether hidden and system items are visible.</param>
    /// <param name="maximumItems">Maximum retained rows.</param>
    /// <param name="omit">Optional worker-side test of a leaf name.</param>
    /// <param name="cancellationToken">Enumeration lifetime.</param>
    /// <returns>Sorted visible metadata.</returns>
    public static FolderSnapshot Read(string directory, FolderOrder order, bool includeHidden, int maximumItems, Predicate<string>? omit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative((int)order);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)order, (int)FolderOrder.Type);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumItems);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumItems, DefaultLimit);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(directory);
        const int ShortListing = 32;
        var bufferSize = maximumItems <= ShortListing ? 0 : DirectoryBufferSize;
        var options = new EnumerationOptions
        { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0, BufferSize = bufferSize };
        var entries = new FileSystemEnumerable<FolderItem>(
            fullPath,
            static (ref entry) => new(entry.FileName.ToString(), entry.IsDirectory, entry.IsDirectory ? 0 : entry.Length, entry.LastWriteTimeUtc.UtcTicks) { Attributes = entry.Attributes },
            options)
        {
            ShouldIncludePredicate = (ref entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return includeHidden || (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;
            },
        };
        var result = CollectEntries(entries, maximumItems, omit, cancellationToken, out var directoryCount, out var truncated, out var attributes);
        Array.Sort(result, Comparers[(int)order]);
        cancellationToken.ThrowIfCancellationRequested();
        return new(fullPath, order, result, directoryCount, truncated, false, attributes);
    }

    /// <summary>Finds an exact item in a filtered projection without building a second index.</summary>
    /// <param name="matches">Visible indexes produced by this snapshot.</param>
    /// <param name="name">Case-sensitive entry name.</param>
    /// <param name="folder">Whether the entry must be a directory.</param>
    /// <returns>The visible row or minus one if absent.</returns>
    public int FindVisibleRow(in FolderMatches matches, string name, bool folder)
    {
        if (Order is FolderOrder.Name or FolderOrder.Type)
        {
            // The backing array stays ascending. Reversing within a group is its own inverse.
            var index = Array.BinarySearch(_items, new(name, folder, 0, 0), Comparers[(int)Order]);
            return index < 0 ? -1 : matches.IndexOf(PhysicalIndex(index));
        }

        // Size and modification time may have changed since the previous snapshot.
        for (var row = 0; row < matches.Count; row++)
        {
            ref readonly var item = ref _items[PhysicalIndex(matches[row])];
            if (item.Name == name && item.IsDirectory == folder)
            {
                return row;
            }
        }

        return -1;
    }

    /// <summary>Reorders retained metadata without enumerating the directory again.</summary>
    /// <param name="order">The entry ordering.</param>
    /// <param name="descending">Whether to reverse the default ordering within folder/file groups.</param>
    /// <param name="token">Cancels reordering.</param>
    /// <returns>An immutable snapshot with folders first and the requested ordering.</returns>
    public FolderSnapshot Reorder(FolderOrder order, bool descending, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative((int)order);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)order, (int)FolderOrder.Type);
        token.ThrowIfCancellationRequested();
        if (Order == order)
        {
            return Descending == descending ? this : Opposite();
        }

        var items = (FolderItem[])_items.Clone();
        Array.Sort(items, Comparers[(int)order]);
        token.ThrowIfCancellationRequested();
        return new(Directory, order, items, _directoryCount, Truncated, descending, Attributes);
    }

    /// <summary>Mirrors ascending selected indexes across the folder and file groups of the opposite view.</summary>
    /// <param name="previous">The unfiltered source snapshot.</param>
    /// <param name="rows">Sorted valid indexes, replaced with indexes in the new display order.</param>
    /// <returns>True when both views share the same entries in opposite directions.</returns>
    public bool TryReverseSelection(FolderSnapshot previous, Span<int> rows)
    {
        ArgumentNullException.ThrowIfNull(previous);
        if (!ReferenceEquals(previous, Volatile.Read(ref _opposite)))
        {
            return false;
        }

        var folders = 0;
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            if (row < _directoryCount)
            {
                folders++;
                rows[index] = _directoryCount - 1 - row;
            }
            else
            {
                rows[index] = _directoryCount + Count - 1 - row;
            }
        }

        rows[..folders].Reverse();
        rows[folders..].Reverse();
        return true;
    }

    /// <summary>Finds case-insensitive filename substrings without copying entry metadata.</summary>
    /// <param name="query">The filename substring. Empty text matches every entry.</param>
    /// <returns>Matching snapshot indexes in snapshot order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int[] Filter(string query) => Filter(query, CancellationToken.None);

    /// <summary>Finds case-insensitive filename substrings without copying entry metadata.</summary>
    /// <param name="query">The filename substring. Empty text matches every entry.</param>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>Matching snapshot indexes in snapshot order.</returns>
    public int[] Filter(string query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        if (_items.Length == 0)
        {
            return [];
        }

        if (query.Length == 0)
        {
            var indexes = new int[_items.Length];
            for (var index = 0; index < indexes.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                indexes[index] = index;
            }

            return indexes;
        }

        var buffer = ArrayPool<int>.Shared.Rent(_items.Length);
        try
        {
            var count = Collect(query, buffer, null, cancellationToken);
            return buffer.AsSpan(0, count).ToArray();
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
    }

    /// <summary>Projects matching rows into a compact, immutable index for a folder view.</summary>
    /// <param name="query">Case-insensitive filename substring.</param>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>Matching logical indexes in display order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FolderMatches Match(string query, CancellationToken cancellationToken) => Match(query, null, cancellationToken);

    /// <summary>Applies an additional predicate to filename candidates in display order.</summary>
    /// <param name="query">Mandatory filename fragment.</param>
    /// <param name="include">Optional additional predicate applied after filename matching.</param>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>Matching logical indexes in display order.</returns>
    public FolderMatches Match(string query, Predicate<FolderItem>? include, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        if ((query.Length == 0 && include is null) || _items.Length == 0)
        {
            return new(_items.Length);
        }

        var buffer = ArrayPool<int>.Shared.Rent(_items.Length);
        try
        {
            var count = Collect(query, buffer, include, cancellationToken);
            return new(buffer.AsSpan(0, count));
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
    }

    /// <summary>Copies used page prefixes into a single sortable array.</summary>
    /// <param name="pages">Full pages followed by the possibly partial final page.</param>
    /// <param name="count">Total retained rows.</param>
    /// <returns>Owned snapshot data.</returns>
    private static FolderItem[] Flatten(ReadOnlySpan<FolderItem[]> pages, int count)
    {
        if (count == 0)
        {
            return [];
        }

        var result = new FolderItem[count];
        var offset = 0;
        foreach (var source in pages)
        {
            var length = Math.Min(source.Length, count - offset);
            source.AsSpan(0, length).CopyTo(result.AsSpan(offset));
            offset += length;
        }

        return result;
    }

    /// <summary>Stages a single pass in borrowed pages and publishes only exact owned storage.</summary>
    /// <param name="entries">Native enumeration.</param>
    /// <param name="limit">Maximum retained entries.</param>
    /// <param name="omit">Optional staging name exclusion.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <param name="directoryCount">Number of retained folders.</param>
    /// <param name="truncated">Whether another eligible row was observed.</param>
    /// <param name="attributes">Union of retained Windows attributes.</param>
    /// <returns>The independently owned rows.</returns>
    private static FolderItem[] CollectEntries(
        FileSystemEnumerable<FolderItem> entries,
        int limit,
        Predicate<string>? omit,
        CancellationToken token,
        out int directoryCount,
        out bool truncated,
        out FileAttributes attributes)
    {
        directoryCount = 0;
        truncated = false;
        attributes = default;
        var pages = ArrayPool<FolderItem[]>.Shared.Rent(1 + ((limit + PageSize - 1) / PageSize));
        var pageCount = 0;
        var used = 0;
        var count = 0;
        FolderItem[] page = [];
        try
        {
            foreach (var entry in entries)
            {
                if (omit?.Invoke(entry.Name) == true)
                {
                    continue;
                }

                if (count == limit)
                {
                    truncated = true;
                    break;
                }

                if (used == page.Length)
                {
                    page = ArrayPool<FolderItem>.Shared.Rent(Math.Min(limit - count, count == 0 ? InitialCapacity : PageSize));
                    pages[pageCount] = page;
                    pageCount++;
                    used = 0;
                }

                if (entry.IsDirectory)
                {
                    directoryCount++;
                }

                attributes |= entry.Attributes;
                page[used] = entry;
                used++;
                count++;
            }

            token.ThrowIfCancellationRequested();
            return Flatten(pages.AsSpan(0, pageCount), count);
        }
        finally
        {
            foreach (var source in pages.AsSpan(0, pageCount))
            {
                ArrayPool<FolderItem>.Shared.Return(source, clearArray: true);
            }

            ArrayPool<FolderItem[]>.Shared.Return(pages, clearArray: true);
        }
    }

    /// <summary>Collects logical indexes into caller-owned scratch storage.</summary>
    /// <param name="query">Filename substring.</param>
    /// <param name="destination">Space for every entry.</param>
    /// <param name="include">Optional additional row filter.</param>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>Number of matching entries.</returns>
    private int Collect(string query, Span<int> destination, Predicate<FolderItem>? include, CancellationToken cancellationToken)
    {
        var count = 0;
        for (var index = 0; index < _items.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref readonly var item = ref _items[PhysicalIndex(index)];
            if (!item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || include?.Invoke(item) == false)
            {
                continue;
            }

            destination[count] = index;
            count++;
        }

        return count;
    }

    /// <summary>Reverses each group independently and preserves array bounds checks for invalid indices.</summary>
    /// <param name="index">The visible row.</param>
    /// <returns>The row in the canonical sort order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int PhysicalIndex(int index)
    {
        if (!Descending || (uint)index >= (uint)_items.Length)
        {
            return index;
        }

        return index < _directoryCount ? _directoryCount - 1 - index : _directoryCount + _items.Length - 1 - index;
    }

    /// <summary>Shares a pair of immutable views so repeated direction changes allocate nothing.</summary>
    /// <returns>The opposite direction for this column.</returns>
    private FolderSnapshot Opposite()
    {
        var existing = Volatile.Read(ref _opposite);
        if (existing is not null)
        {
            return existing;
        }

        var reversed = new FolderSnapshot(Directory, Order, _items, _directoryCount, Truncated, !Descending, Attributes);
        Volatile.Write(ref reversed._opposite, this);
        _ = Interlocked.CompareExchange(ref _opposite, reversed, null);
        return Volatile.Read(ref _opposite)!;
    }

    /// <summary>Compares entries using a shared ordering and deterministic filename tie breaks.</summary>
    /// <param name="order">The entry ordering.</param>
    internal sealed class ItemComparer(FolderOrder order) : IComparer<FolderItem>
    {
        /// <inheritdoc/>
        public int Compare(FolderItem x, FolderItem y)
        {
            var comparison = y.IsDirectory.CompareTo(x.IsDirectory);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = order switch
            {
                FolderOrder.Modified => y.ModifiedTicks.CompareTo(x.ModifiedTicks),
                FolderOrder.Size => y.Size.CompareTo(x.Size),
                FolderOrder.Type => Path.GetExtension(x.Name.AsSpan()).CompareTo(Path.GetExtension(y.Name.AsSpan()), StringComparison.OrdinalIgnoreCase),
                _ => 0,
            };
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = StringComparer.OrdinalIgnoreCase.Compare(x.Name, y.Name);
            return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(x.Name, y.Name);
        }
    }
}
