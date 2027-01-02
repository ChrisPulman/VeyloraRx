// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Maintains a bounded collection of independent explorer histories.</summary>
internal sealed class ExplorerTabs
{
    /// <summary>Maximum number of open tabs.</summary>
    internal const int TabLimit = 8;

    /// <summary>Maximum number of locations retained per tab.</summary>
    private const int HistoryLimit = 32;

    /// <summary>The open histories.</summary>
    private readonly List<History> _tabs = [new()];

    /// <summary>Recently closed histories in closing order, local to this window.</summary>
    private readonly List<(int Index, History Tab)> _closed = [];

    /// <summary>Gets the current location.</summary>
    internal string Path => _tabs[Selected].Path;

    /// <summary>Gets or sets the current tab's search text without retaining a result snapshot.</summary>
    internal string Filter
    {
        get => _tabs[Selected].Filter;
        set => _tabs[Selected].Filter = value;
    }

    /// <summary>Gets a value indicating whether the selected history can go back.</summary>
    internal bool CanBack => _tabs[Selected].Position > 0;

    /// <summary>Gets a value indicating whether the selected history can go forward.</summary>
    internal bool CanForward => _tabs[Selected].Position < _tabs[Selected].Paths.Count - 1;

    /// <summary>Gets a value indicating whether a closed history fits in this window.</summary>
    internal bool CanReopen => _closed.Count != 0 && Count < TabLimit;

    /// <summary>Gets the number of open tabs.</summary>
    internal int Count => _tabs.Count;

    /// <summary>Gets the selected tab index.</summary>
    internal int Selected { get; private set; }

    /// <summary>Gets the current location in a tab.</summary>
    /// <param name="index">Tab index.</param>
    /// <returns>The location.</returns>
    internal string this[int index] => _tabs[index].Path;

    /// <summary>Visits a location, discarding forward history.</summary>
    /// <param name="path">Location to visit.</param>
    internal void Visit(string path)
    {
        var history = _tabs[Selected];
        history.Filter = string.Empty;
        if (string.Equals(history.Path, path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        history.Paths.RemoveRange(history.Position + 1, history.Paths.Count - history.Position - 1);
        if (history.Paths.Count == HistoryLimit)
        {
            history.Paths.RemoveAt(0);
        }

        history.Paths.Add(path);
        history.Position = history.Paths.Count - 1;
    }

    /// <summary>Moves to the previous location.</summary>
    /// <returns>Whether the location changed.</returns>
    internal bool Back()
    {
        if (!CanBack)
        {
            return false;
        }

        Filter = string.Empty;
        _tabs[Selected].Position--;
        return true;
    }

    /// <summary>Moves to the next location.</summary>
    /// <returns>Whether the location changed.</returns>
    internal bool Forward()
    {
        if (!CanForward)
        {
            return false;
        }

        Filter = string.Empty;
        _tabs[Selected].Position++;
        return true;
    }

    /// <summary>Opens and selects an empty tab.</summary>
    /// <returns>Whether a tab was opened.</returns>
    internal bool Add()
    {
        if (_tabs.Count == TabLimit)
        {
            return false;
        }

        _tabs.Add(new());
        Selected = _tabs.Count - 1;
        return true;
    }

    /// <summary>Copies the active history and cursor into an independent adjacent tab.</summary>
    /// <returns>Whether a slot was available.</returns>
    internal bool Duplicate()
    {
        if (Count == TabLimit)
        {
            return false;
        }

        var source = _tabs[Selected];
        var copy = new History([.. source.Paths]) { Position = source.Position, Filter = source.Filter };
        _tabs.Insert(Selected + 1, copy);
        Selected++;
        return true;
    }

    /// <summary>Adds all selected folders in display order and activates the first without visiting intermediate locations.</summary>
    /// <param name="folders">Verified directory paths from one file list.</param>
    /// <returns>False if the entire selection cannot fit.</returns>
    internal bool AddFolders(ReadOnlySpan<string> folders)
    {
        if (folders.Length > TabLimit - Count)
        {
            return false;
        }

        var first = Count;
        foreach (var folder in folders)
        {
            var history = new History();
            history.Paths[0] = folder;
            _tabs.Add(history);
        }

        _ = Select(first);
        return true;
    }

    /// <summary>Closes the selected tab and selects an adjacent tab.</summary>
    /// <returns>Whether a tab was closed.</returns>
    internal bool Close()
    {
        if (_tabs.Count == 1)
        {
            return false;
        }

        if (_closed.Count == TabLimit - 1)
        {
            _closed.RemoveAt(0);
        }

        _closed.Add((Selected, _tabs[Selected]));
        _tabs.RemoveAt(Selected);
        if (Selected == _tabs.Count)
        {
            Selected--;
        }

        return true;
    }

    /// <summary>Reinserts the last closed history with its navigation cursor intact.</summary>
    /// <returns>Whether a history could be restored.</returns>
    internal bool Reopen()
    {
        if (!CanReopen)
        {
            return false;
        }

        // Later closes are undone first, so the original slot is always available.
        var (index, tab) = _closed[^1];
        _tabs.Insert(index, tab);
        _closed.RemoveAt(_closed.Count - 1);
        Selected = index;
        return true;
    }

    /// <summary>Selects an open tab.</summary>
    /// <param name="index">Tab index.</param>
    /// <returns>Whether the selected tab changed.</returns>
    internal bool Select(int index)
    {
        if ((uint)index >= (uint)_tabs.Count || index == Selected)
        {
            return false;
        }

        Selected = index;
        return true;
    }

    /// <summary>Locations and cursor for one tab.</summary>
    /// <param name="paths">Independent copy of a duplicated navigation history.</param>
    private sealed class History(List<string>? paths = null)
    {
        /// <summary>Gets the locations in navigation order.</summary>
        internal List<string> Paths { get; } = paths ?? [string.Empty];

        /// <summary>Gets or sets the latest query in this tab.</summary>
        internal string Filter { get; set; } = string.Empty;

        /// <summary>Gets or sets the current position.</summary>
        internal int Position { get; set; }

        /// <summary>Gets the current location.</summary>
        internal string Path => Paths[Position];
    }
}
