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

    /// <summary>Cached orderings shared by snapshots.</summary>
    private static readonly ItemComparer[] Comparers = [new(FolderOrder.Name), new(FolderOrder.Modified), new(FolderOrder.Size), new(FolderOrder.Type)];

    /// <summary>The sorted entry metadata.</summary>
    private readonly FolderItem[] _items;

    /// <summary>Initializes a new instance of the <see cref="FolderSnapshot"/> class.</summary>
    /// <param name="directory">The absolute directory path.</param>
    /// <param name="order">The entry ordering.</param>
    /// <param name="items">The sorted entries.</param>
    /// <param name="truncated">Whether additional entries were omitted.</param>
    /// <param name="descending">Whether the default ordering is reversed within each group.</param>
    /// <param name="attributes">Union of the enumerated attributes.</param>
    private FolderSnapshot(string directory, FolderOrder order, FolderItem[] items, bool truncated, bool descending = false, FileAttributes attributes = default)
    {
        Directory = directory;
        Order = order;
        _items = items;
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
    public FolderItem this[int index] => _items[index];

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
    public static FolderSnapshot Read(string directory, FolderOrder order, bool includeHidden, int maximumItems, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative((int)order);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)order, (int)FolderOrder.Type);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumItems);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumItems, DefaultLimit);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(directory);
        var options = new EnumerationOptions
        { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0 };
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
        var items = new List<FolderItem>(Math.Min(maximumItems, InitialCapacity));
        var truncated = false;
        FileAttributes attributes = default;
        foreach (var entry in entries)
        {
            if (items.Count == maximumItems)
            {
                truncated = true;
                break;
            }

            attributes |= entry.Attributes;
            items.Add(entry);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var result = items.ToArray();
        Array.Sort(result, Comparers[(int)order]);
        cancellationToken.ThrowIfCancellationRequested();
        return new(fullPath, order, result, truncated, attributes: attributes);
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
        if (Order == order && Descending == descending)
        {
            return this;
        }

        var items = (FolderItem[])_items.Clone();
        if (Order != order)
        {
            Array.Sort(items, Comparers[(int)order]);
        }

        if (Order == order || descending)
        {
            var directoryCount = 0;
            while (directoryCount < items.Length && items[directoryCount].IsDirectory)
            {
                directoryCount++;
            }

            Array.Reverse(items, 0, directoryCount);
            Array.Reverse(items, directoryCount, items.Length - directoryCount);
        }

        token.ThrowIfCancellationRequested();
        return new(Directory, order, items, Truncated, descending, Attributes);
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
            var count = 0;
            for (var index = 0; index < _items.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_items[index].Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                buffer[count] = index;
                count++;
            }

            return buffer.AsSpan(0, count).ToArray();
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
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
