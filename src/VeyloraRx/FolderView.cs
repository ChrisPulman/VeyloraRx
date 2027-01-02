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
    private readonly FolderMatches _matches;

    /// <summary>Confirmed rename to follow when reconciling the next snapshot.</summary>
    private (string? From, string? To) _rename;

    /// <summary>Direct-mapped cache for the current viewport.</summary>
    private (int Key, Tile Row)[]? _recent;

    /// <summary>Allocated only when detailed columns are visible.</summary>
    private (int Key, (string Date, string Kind, string Size) Data)[]? _columns;

    /// <summary>Initializes a new instance of the <see cref="FolderView"/> class.</summary>
    /// <param name="snapshot">Immutable metadata.</param>
    /// <param name="filter">Name fragment.</param>
    /// <param name="token">Filter lifetime.</param>
    internal FolderView(FolderSnapshot snapshot, string filter, CancellationToken token)
    {
        _snapshot = snapshot;
        _matches = FileQuery.Parse(filter) is { } query
            ? query.Filter(snapshot, token)
            : snapshot.Match(filter, token);
        Count = _matches.Count;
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

    /// <summary>Gets the first volume after filtered sync locations, or null outside This PC.</summary>
    internal int? FirstDrive { get; init; }

    /// <summary>Gets or sets the device generation at publication of a connected locations list.</summary>
    internal long DeviceGeneration { get; set; }

    /// <summary>Gets whether this projection consists of file hits from the shared drive index.</summary>
    internal bool IsIndexed => IndexQuery is not null;

    /// <summary>Gets the exact query shared by successive index publications.</summary>
    internal string? IndexQuery { get; init; }

    /// <summary>Gets or sets the desktop-owned drive detail cache.</summary>
    internal DriveStorage? Storage { get; set; }

    /// <summary>Gets the visible sync state cache for a provider-backed folder.</summary>
    internal SyncBadges? Badges { get; private set; }

    /// <summary>Gets the small menu for non-directory views.</summary>
    private Tile[] Items { get; } = [];

    /// <summary>Formats a compact size using binary units.</summary>
    /// <param name="size">File length.</param>
    /// <returns>Size for the details view.</returns>
    internal static string Bytes(long size)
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
            var item = Items[index];
            return index >= FirstDrive && Storage is { } storage ? item with { Metadata = storage.Get(item.Target).Summary } : item;
        }

        var sourceIndex = _matches[index];
        _recent ??= new (int, Tile)[Math.Min(Count, Capacity)];
        ref var slot = ref _recent[index % Capacity];
        var key = index + 1;
        if (slot.Key != key)
        {
            var item = _snapshot[sourceIndex];
            var target = Path.Join(Directory, item.Name);
            slot = (key, new(item.Name, item.IsDirectory ? Desktop.BrowseItem : "file", target)
            {
                Remote = (item.Attributes & SyncState.Remote) != 0,
                Redirected = (item.Attributes & FileAttributes.ReparsePoint) != 0,
            });
        }

        // Context menus request compact rows even while the list paints tiles.
        var row = slot.Row;
        if (compact)
        {
            row = row with { Metadata = null };
        }
        else if (row.Metadata is null)
        {
            row = row with { Metadata = Describe(_snapshot[sourceIndex]) };
            slot.Row = row;
        }

        if (Badges is null)
        {
            return row;
        }

        var attributes = _snapshot[sourceIndex].Attributes;
        return row with { Sync = Badges.Get(index, row.Target, attributes) };
    }

    /// <summary>Identifies ordinary child folders without probing drives or provider paths.</summary>
    /// <param name="index">Visible row in the sorted or filtered snapshot.</param>
    /// <returns>Whether this row can share the Windows stock folder image.</returns>
    internal bool IsOrdinaryFolder(int index)
    {
        const FileAttributes Mask = FileAttributes.Directory | FileAttributes.ReparsePoint | SyncState.Remote;
        return _snapshot is not null && (uint)index < (uint)Count && (_snapshot[_matches[index]].Attributes & Mask) == FileAttributes.Directory;
    }

    /// <summary>Versions a visible image without probing storage or formatting row text.</summary>
    /// <param name="index">Visible row in the filtered projection.</param>
    /// <param name="pixels">Physical icon dimension.</param>
    /// <returns>The observed write time and length, or the shared unversioned key.</returns>
    internal (long Modified, long Size) ImageVersion(int index, int pixels)
    {
        if (pixels < Windows.CachedThumbnail.Minimum || _snapshot is null || (uint)index >= (uint)Count)
        {
            return default;
        }

        var item = _snapshot[_matches[index]];
        return Windows.CachedThumbnail.Eligible(Path.GetExtension(item.Name.AsSpan()), item.Attributes, pixels)
            ? (item.ModifiedTicks, item.Size)
            : default;
    }

    /// <summary>Finds a navigation target only in an actual directory listing.</summary>
    /// <param name="focus">Exact name and kind to locate.</param>
    /// <returns>Matching visible row or minus one.</returns>
    internal int Locate(FolderFocus focus) => _snapshot?.FindVisibleRow(_matches, focus.Name, focus.Folder) ?? -1;

    /// <summary>Resolves a visible folder row without formatting columns or requesting provider state.</summary>
    /// <param name="index">List index, or minus one for the background.</param>
    /// <returns>The hovered child directory or the current folder for other rows.</returns>
    internal string DropDirectory(int index)
    {
        if (_snapshot is null || (uint)index >= (uint)Count)
        {
            return Directory;
        }

        var item = _snapshot[_matches[index]];
        return item.IsDirectory ? Path.Join(Directory, item.Name) : Directory;
    }

    /// <summary>Checks a folder batch without building paths, formatting columns or querying providers.</summary>
    /// <param name="rows">Native selection in the current projection.</param>
    /// <returns>Whether one window can open every selected folder.</returns>
    internal bool CanOpenFolders(ReadOnlySpan<int> rows)
    {
        if (rows.Length is < 1 or > ExplorerTabs.TabLimit)
        {
            return false;
        }

        foreach (var index in rows)
        {
            if ((uint)index >= (uint)Count)
            {
                return false;
            }

            if (_snapshot is null)
            {
                ref readonly var item = ref Items[index];
                if (item.Verb != Desktop.BrowseItem || !Desktop.CanShowProperties(item))
                {
                    return false;
                }
            }
            else if (!_snapshot[_matches[index]].IsDirectory)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds the boundary between visible folders and files in either sort direction.</summary>
    /// <returns>Number of leading folders, or zero on a locations page.</returns>
    internal int CountVisibleFolders()
    {
        if (_snapshot is null)
        {
            return 0;
        }

        var first = 0;
        var end = Count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_snapshot[_matches[middle]].IsDirectory)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first;
    }

    /// <summary>Collects matching visible indexes directly from sorted metadata without formatting rows.</summary>
    /// <param name="index">Single selected row.</param>
    /// <param name="rows">Scratch storage sized for the visible projection.</param>
    /// <param name="command">File property to match.</param>
    /// <returns>Number of matching files or folders.</returns>
    internal int MatchingFiles(int index, Span<int> rows, int command)
    {
        if (_snapshot is null || (uint)index >= (uint)Count)
        {
            return 0;
        }

        var source = _snapshot[_matches[index]];
        var extension = Path.GetExtension(source.Name.AsSpan());
        var count = 0;
        for (var i = 0; i < Count; i++)
        {
            var item = _snapshot[_matches[i]];
            if (item.IsDirectory != source.IsDirectory)
            {
                continue;
            }

            var matches = command switch
            {
                Desktop.MarkSize => item.Size == source.Size,
                Desktop.MarkAttributes => item.Attributes == source.Attributes,
                _ => source.IsDirectory || extension.Equals(Path.GetExtension(item.Name.AsSpan()), StringComparison.OrdinalIgnoreCase),
            };

            if (!matches)
            {
                continue;
            }

            rows[count] = i;
            count++;
        }

        return count;
    }

    /// <summary>Resolves a bounded group of folders without opening files or enumerating target directories.</summary>
    /// <param name="indexes">Indexes from a single list selection.</param>
    /// <param name="read">Count actually reported by the control.</param>
    /// <param name="foldersOnly">Require directories for navigation, or accept files for path copying.</param>
    /// <returns>All folder paths in list order, or no paths if any row is unsuitable.</returns>
    internal string[] FolderPaths(ReadOnlySpan<int> indexes, int read, bool foldersOnly = true)
    {
        if (read != indexes.Length)
        {
            return [];
        }

        var paths = new string[indexes.Length];
        for (var i = 0; i < indexes.Length; i++)
        {
            var index = indexes[i];
            if ((uint)index >= (uint)Count)
            {
                return [];
            }

            var row = Row(index, true);
            if ((foldersOnly && row.Verb != Desktop.BrowseItem) || !Desktop.CanShowProperties(row))
            {
                return [];
            }

            paths[i] = row.Target;
        }

        return paths;
    }

    /// <summary>Captures transfer targets without formatting columns or scheduling sync badge reads.</summary>
    /// <param name="indexes">Selected visible rows.</param>
    /// <param name="includeLocations">Allow validated locations for read-only exports.</param>
    /// <returns>All paths or an empty batch when any row is unsupported.</returns>
    internal string[] TransferPaths(ReadOnlySpan<int> indexes, bool includeLocations = false)
    {
        if (_snapshot is null)
        {
            return includeLocations ? FolderPaths(indexes, indexes.Length, false) : [];
        }

        var paths = new string[indexes.Length];
        for (var i = 0; i < indexes.Length; i++)
        {
            var index = indexes[i];
            if ((uint)index >= (uint)Count)
            {
                return [];
            }

            var item = _snapshot[_matches[index]];
            paths[i] = Path.Join(Directory, item.Name);
        }

        return paths;
    }

    /// <summary>Projects a visible row to separate Explorer columns.</summary>
    /// <param name="index">Index in the filtered view.</param>
    /// <returns>Date, kind and size for painting.</returns>
    internal (string Date, string Kind, string Size) Columns(int index)
    {
        if (Storage is { } storage)
        {
            if (index < FirstDrive)
            {
                return (string.Empty, string.Empty, string.Empty);
            }

            var details = storage.Get(Items[index].Target);
            return (details.Free, details.Total, details.Bin);
        }

        _columns ??= new (int, (string, string, string))[Math.Min(Count, Capacity)];
        ref var hit = ref _columns[index % Capacity];
        if (hit.Key != index + 1)
        {
            hit = (index + 1, FormatColumns(index));
        }

        return hit.Data;
    }

    /// <summary>Records a completed rename only for the affected folder.</summary>
    /// <param name="source">Original full path.</param>
    /// <param name="name">Confirmed destination leaf name.</param>
    internal void FollowRename(string source, string? name)
    {
        if (name is not null && Path.GetDirectoryName(source) == Directory)
        {
            _rename = (Path.GetFileName(source), name);
        }
    }

    /// <summary>Tests whether the same directory was republished without resetting selection.</summary>
    /// <param name="previous">Previously displayed rows.</param>
    /// <param name="pending">Whether a new navigation or filter requires fresh selection.</param>
    /// <returns>Whether to reconcile native selection instead of initializing the list.</returns>
    internal bool IsRefreshOf(FolderView previous, bool pending) =>
        !pending && previous.Count != 0 && SameSource(previous);

    /// <summary>Preserves the viewport on refresh while allowing an explicit sort to follow focus.</summary>
    /// <param name="previous">Prior snapshot of the same folder.</param>
    /// <param name="top">First visible native row before changing the list count.</param>
    /// <param name="keys">Reusable selection scratch storage.</param>
    /// <returns>The surviving row, a nearby position or minus one after changing order.</returns>
    internal int ScrollAnchor(FolderView previous, int top, HashSet<(string Name, bool Folder)> keys)
    {
        if (_snapshot is not null && (_snapshot.Order != previous._snapshot!.Order || _snapshot.Descending != previous._snapshot.Descending))
        {
            return -1;
        }

        if (top <= 0)
        {
            return 0;
        }

        Span<int> row = [top];
        return Remap(previous, row, 1, keys) == 1 ? row[0] : Math.Min(top, Count - 1);
    }

    /// <summary>Remaps sorted selected indexes in place using exact names and file or directory kind.</summary>
    /// <param name="previous">Previous snapshot of this folder.</param>
    /// <param name="rows">Selected indexes in the previous view.</param>
    /// <param name="read">Number of indexes returned by the native list.</param>
    /// <param name="keys">Reusable scratch space for shifted batches.</param>
    /// <returns>Number of surviving indexes in current display order.</returns>
    internal int Remap(FolderView previous, Span<int> rows, int read, HashSet<(string Name, bool Folder)> keys)
    {
        if (DeviceGeneration != previous.DeviceGeneration || read != rows.Length || (!rows.IsEmpty && (uint)rows[^1] >= (uint)previous.Count))
        {
            return 0;
        }

        if (TryReverse(previous, rows))
        {
            return rows.Length;
        }

        foreach (var row in rows)
        {
            if ((uint)row >= (uint)Count || Key(row) != previous.SelectionKey(row))
            {
                return UseLookup(previous, rows.Length) ? FindSparse(previous, rows) : FindBatch(previous, rows, keys);
            }
        }

        return rows.Length;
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

    /// <summary>Distinguishes connected locations, indexed files, directories and transient menus.</summary>
    /// <param name="previous">Last published view.</param>
    /// <returns>Whether selection identities have the same meaning.</returns>
    private bool SameSource(FolderView previous)
    {
        if (FirstDrive.HasValue)
        {
            return previous.FirstDrive.HasValue;
        }

        return IsIndexed ? IndexQuery == previous.IndexQuery : _snapshot is not null && Directory == previous.Directory;
    }

    /// <summary>Maps a complete projection through its cached opposite order.</summary>
    /// <param name="previous">Original projection.</param>
    /// <param name="rows">Selected indexes in display order.</param>
    /// <returns>Whether both projections use all entries of the same reversed snapshot.</returns>
    private bool TryReverse(FolderView previous, Span<int> rows) =>
        _snapshot is not null && Count == _snapshot.Count && previous.Count == previous._snapshot!.Count && _snapshot.TryReverseSelection(previous._snapshot, rows);

    /// <summary>Resolves a selected name after a successful local rename.</summary>
    /// <param name="index">Previous visible index.</param>
    /// <returns>Name and entry kind expected in the replacement list.</returns>
    private (string Name, bool Folder) SelectionKey(int index)
    {
        var key = Key(index);
        return key.Name == _rename.From ? (_rename.To!, key.Folder) : key;
    }

    /// <summary>Reads identity without creating paths or formatted rows.</summary>
    /// <param name="index">Visible row.</param>
    /// <returns>Exact name and entry kind.</returns>
    private (string Name, bool Folder) Key(int index)
    {
        if (_snapshot is null)
        {
            return (Items[index].Target, index < FirstDrive.GetValueOrDefault());
        }

        var item = _snapshot[_matches[index]];
        return (item.Name, item.IsDirectory);
    }

    /// <summary>Limits repeated binary searches to sparse selections with distinct keys.</summary>
    /// <param name="previous">The original view with any pending rename.</param>
    /// <param name="count">Number of selected rows.</param>
    /// <returns>Whether to find each selected name separately.</returns>
    private bool UseLookup(FolderView previous, int count)
    {
        const int RowsPerLookup = 32;
        return _snapshot is not null && (count == 1 || (count <= Count / RowsPerLookup && previous._rename.From is null
            && _snapshot.Order is FolderOrder.Name or FolderOrder.Type));
    }

    /// <summary>Compacts surviving row indexes in place and restores display order.</summary>
    /// <param name="previous">Original folder view.</param>
    /// <param name="rows">Selection storage.</param>
    /// <returns>Number of surviving rows.</returns>
    private int FindSparse(FolderView previous, Span<int> rows)
    {
        var written = 0;
        foreach (var row in rows)
        {
            var key = previous.SelectionKey(row);
            var match = _snapshot!.FindVisibleRow(_matches, key.Name, key.Folder);
            if (match < 0)
            {
                continue;
            }

            rows[written] = match;
            written++;
        }

        rows[..written].Sort();
        return written;
    }

    /// <summary>Resolves a shifted selection in one pass over the current metadata.</summary>
    /// <param name="previous">Original folder view.</param>
    /// <param name="rows">Selected indexes to replace.</param>
    /// <param name="keys">Scratch set shared across synchronous updates.</param>
    /// <returns>Number of surviving rows.</returns>
    private int FindBatch(FolderView previous, Span<int> rows, HashSet<(string Name, bool Folder)> keys)
    {
        foreach (var row in rows)
        {
            _ = keys.Add(previous.SelectionKey(row));
        }

        var written = 0;
        for (var index = 0; index < Count && written < rows.Length; index++)
        {
            if (!keys.Remove(Key(index)))
            {
                continue;
            }

            rows[written] = index;
            written++;
        }

        keys.Clear();
        return written;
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

        var item = _snapshot[_matches[index]];
        var date = new DateTime(item.ModifiedTicks, DateTimeKind.Utc).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        var extension = Path.GetExtension(item.Name);
        var kind = extension.Length == 0 ? "File" : extension[1..];
        return item.IsDirectory ? (date, "File folder", string.Empty) : (date, kind, Bytes(item.Size));
    }
}
