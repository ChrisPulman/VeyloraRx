// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Shelf;

namespace VeyloraRx;

/// <summary>Virtual directory rows. Only a small window of formatted rows is retained.</summary>
[System.Diagnostics.DebuggerDisplay("{Directory} ({Count})")]
internal sealed class FolderView
{
    /// <summary>Number of recently painted slots.</summary>
    private const int Capacity = 32;

    /// <summary>Metadata published by the folder worker.</summary>
    private readonly FolderSnapshot? _snapshot;

    /// <summary>Optional positions of filtered entries.</summary>
    private readonly int[]? _matches;

    /// <summary>Direct-mapped cache for the current viewport.</summary>
    private readonly (int Key, Tile Row)[] _recent = new (int Key, Tile Row)[Capacity];

    /// <summary>Allocated only when detailed columns are visible.</summary>
    private (int Key, (string Date, string Kind, string Size) Data)[]? _columns;

    /// <summary>Initializes a new instance of the <see cref="FolderView"/> class.</summary>
    /// <param name="snapshot">Immutable metadata.</param>
    /// <param name="filter">Name fragment.</param>
    /// <param name="token">Filter lifetime.</param>
    internal FolderView(FolderSnapshot snapshot, string filter, CancellationToken token)
    {
        _snapshot = snapshot;
        _matches = filter.Length == 0 ? null : snapshot.Filter(filter, token);
        Count = _matches?.Length ?? snapshot.Count;
        Directory = snapshot.Directory;
        Cue = snapshot.Truncated ? $"Partial list   ·   {Directory}" : Directory;
    }

    /// <summary>Initializes a new instance of the <see cref="FolderView"/> class.</summary>
    /// <param name="cue">Edit prompt.</param>
    /// <param name="items">A short menu or the available drives.</param>
    internal FolderView(string cue, params Tile[] items)
    {
        Cue = cue;
        Items = items;
        Count = items.Length;
    }

    /// <summary>Gets the path for this folder snapshot.</summary>
    internal string Directory { get; } = string.Empty;

    /// <summary>Gets the search prompt.</summary>
    internal string Cue { get; }

    /// <summary>Gets the number of visible entries.</summary>
    internal int Count { get; }

    /// <summary>Gets the sync roots paired with these rows before publication.</summary>
    internal Tile[] Places { get; init; } = [];

    /// <summary>Gets the visible sync state cache for a provider-backed folder.</summary>
    internal SyncBadges? Badges { get; private set; }

    /// <summary>Gets the small menu for non-directory views.</summary>
    private Tile[] Items { get; } = [];

    /// <summary>Matches whole directory components so a similarly named sibling stays local.</summary>
    /// <param name="path">Folder being browsed.</param>
    /// <param name="places">Registered locations.</param>
    /// <returns>Whether this is a provider location.</returns>
    internal static bool IsSyncLocation(string path, ReadOnlySpan<Tile> places)
    {
        foreach (var place in places)
        {
            var root = place.Target;
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && (path.Length == root.Length || Path.EndsInDirectorySeparator(root) || path[root.Length] == Path.DirectorySeparatorChar))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Enables provider lookups only inside sync roots or for folders containing placeholders.</summary>
    /// <param name="places">Registered local sync folders.</param>
    /// <param name="ready">UI invalidation callback.</param>
    internal void BindStatus(ReadOnlySpan<Tile> places, Action ready)
    {
        const FileAttributes Provider = SyncState.Pinned | SyncState.Unpinned | SyncState.Remote;
        if (_snapshot is not null && ((_snapshot.Attributes & Provider) != 0 || IsSyncLocation(Directory, places)))
        {
            Badges = new(ready);
        }
    }

    /// <summary>Returns an entry, formatting only rows that become visible.</summary>
    /// <param name="index">Visible index.</param>
    /// <param name="compact">Skip formatting date and size in the single-line view.</param>
    /// <returns>The selected row.</returns>
    internal Tile Row(int index, bool compact = false)
    {
        if (_snapshot is null)
        {
            return Items[index];
        }

        var sourceIndex = _matches?[index] ?? index;
        ref var slot = ref _recent[index % Capacity];
        var key = compact ? ~index : index + 1;
        if (slot.Key != key)
        {
            var item = _snapshot[sourceIndex];
            var target = Path.Join(Directory, item.Name);
            slot = (key, new(item.Name, item.IsDirectory ? "browse" : "file", target) { Metadata = compact ? null : Describe(item) });
        }

        var row = slot.Row;
        if (Badges is null)
        {
            return row;
        }

        var attributes = _snapshot[sourceIndex].Attributes;
        return row with { Sync = Badges.Get(index, row.Target, attributes), Remote = (attributes & SyncState.Remote) != 0 };
    }

    /// <summary>Projects a visible row to separate Explorer columns.</summary>
    /// <param name="index">Index in the filtered view.</param>
    /// <returns>Date, kind and size for painting.</returns>
    internal (string Date, string Kind, string Size) Columns(int index)
    {
        _columns ??= new (int, (string, string, string))[Capacity];
        ref var hit = ref _columns[index % Capacity];
        if (hit.Key != index + 1)
        {
            hit = (index + 1, FormatColumns(index));
        }

        return hit.Data;
    }

    /// <summary>Builds details only for a visible two-line row.</summary>
    /// <param name="item">Cached directory entry.</param>
    /// <returns>Type or size and local modification time.</returns>
    private static string Describe(in FolderItem item)
    {
        var modified = new DateTime(item.ModifiedTicks, DateTimeKind.Utc).ToLocalTime();
        var kind = item.IsDirectory ? "Folder" : Bytes(item.Size);
        return string.Create(CultureInfo.InvariantCulture, $"{kind}   ·   {modified:yyyy-MM-dd HH:mm}");
    }

    /// <summary>Formats a compact size using binary units.</summary>
    /// <param name="size">File length.</param>
    /// <returns>Size for the details view.</returns>
    private static string Bytes(long size)
    {
        const int Unit = 1024;
        const int Mega = Unit * Unit;
        if (size < Unit)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{size} B");
        }

        return size < Mega
            ? string.Create(CultureInfo.InvariantCulture, $"{(double)size / Unit:0.#} KiB")
            : string.Create(CultureInfo.InvariantCulture, $"{(double)size / Mega:0.#} MiB");
    }

    /// <summary>Formats metadata once when a row becomes visible.</summary>
    /// <param name="index">Virtual row.</param>
    /// <returns>Formatted cells.</returns>
    private (string Date, string Kind, string Size) FormatColumns(int index)
    {
        if (_snapshot is null)
        {
            var tile = Items[index];
            return (string.Empty, tile.Verb == "file" ? "File" : "Location", string.Empty);
        }

        var item = _snapshot[_matches?[index] ?? index];
        var date = new DateTime(item.ModifiedTicks, DateTimeKind.Utc).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        var extension = Path.GetExtension(item.Name);
        var kind = extension.Length == 0 ? "File" : extension[1..];
        return item.IsDirectory ? (date, "File folder", string.Empty) : (date, kind, Bytes(item.Size));
    }
}
