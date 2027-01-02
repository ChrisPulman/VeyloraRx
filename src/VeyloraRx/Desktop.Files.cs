// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;
using VeyloraRx.Core;
using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns the virtual file list and folder subscription on the window thread.</summary>
internal sealed partial class Desktop
{
    /// <summary>Explorer toolbar identifiers.</summary>
    internal const int UpButton = 112;

    /// <summary>Opens display options.</summary>
    internal const int ViewButton = 113;

    /// <summary>Opens file actions.</summary>
    internal const int FilesButton = 114;

    /// <summary>Opens a separate Explorer at the current path.</summary>
    internal const int ExplorerButton = 115;

    /// <summary>Inverts the selection in the current compact projection.</summary>
    internal const int InvertButton = 116;

    /// <summary>Direct file window command shared by the launcher header and global shortcut.</summary>
    internal const int FileWindowButton = 117;

    /// <summary>Virtual list identifier.</summary>
    internal const int FolderList = 202;

    /// <summary>Extended-selection virtual ListBox shared by the two file surfaces.</summary>
    private const uint FileListStyle = 0x50212911;

    /// <summary>Sets selected rows in an extended-selection list.</summary>
    private const uint SetSelection = 0x185;

    /// <summary>Reads selected indexes independently of the keyboard caret.</summary>
    private const uint SelectedIndexes = 0x191;

    /// <summary>Maximum number of paths captured on the window thread.</summary>
    private const int MaximumItems = 1024;

    /// <summary>Publishes shared account discovery to active file lists on the UI thread.</summary>
    private readonly Signal<Lazy<Tile[]>> _locationChanges = new();

    /// <summary>Publishes drive refreshes on the UI thread. True indicates a device change.</summary>
    private readonly Signal<bool> _driveChanges = new();

    /// <summary>One native directory watcher per active path across compact and standalone lists.</summary>
    private readonly FolderWatchHub _folderWatches = new(FolderFeed.Observe);

    /// <summary>Scratch keys for shifted selections shared across the desktop thread.</summary>
    private readonly HashSet<(string Name, bool Folder)> _selectionKeys = [];

    /// <summary>Compact list subscription to sync root changes.</summary>
    private IDisposable? _compactLocations;

    /// <summary>Compact list subscription to drive changes.</summary>
    private IDisposable? _compactDrives;

    /// <summary>Number of selected compact rows. One follows the launcher's reactive index.</summary>
    private int _compactCount = 1;

    /// <summary>Large selection scratch space shared by all file lists on the desktop thread.</summary>
    private int[] _selectionRows = [];

    /// <summary>Folder projection and filter suspended by the compact menu.</summary>
    private (FolderView? View, string? Filter, int Count) _menuOrigin;

    /// <summary>Selected indexes retained separately from scratch space used by other windows.</summary>
    private int[] _menuRows = [];

    /// <summary>Paths captured before the list is replaced by the action menu.</summary>
    private string[] _menuPaths = [];

    /// <summary>Folder-only selection frozen while the compact command menu is visible.</summary>
    private string[] _menuFolders = [];

    /// <summary>Current immutable view with UI-local row formatting.</summary>
    private FolderView _files = new("Connected drives");

    /// <summary>Original launcher list.</summary>
    private nint _launcherList;

    /// <summary>Virtual no-data list.</summary>
    private nint _virtualList;

    /// <summary>Current page lifetime.</summary>
    private CancellationTokenSource? _folderLifetime;

    /// <summary>Current worker.</summary>
    private FolderFeed? _feed;

    /// <summary>Selected directory.</summary>
    private string _directory = string.Empty;

    /// <summary>Ordering retained for this session.</summary>
    private FolderOrder _order;

    /// <summary>Whether compact rows reverse the selected column's default order.</summary>
    private bool _reverseOrder;

    /// <summary>Show hidden entries.</summary>
    private bool _hidden;

    /// <summary>Use one line per entry.</summary>
    private bool _compact;

    /// <summary>Prevents applying a new query to a row from the previous view.</summary>
    private bool _folderPending;

    /// <summary>One shared predicate for worker-side transfer staging checks.</summary>
    private Predicate<string>? _omitStaging;

    /// <summary>Active compact search across drives.</summary>
    private bool _driveFilter;

    /// <summary>Requested folder version.</summary>
    private long _folderRevision;

    /// <summary>Shared display data for mounted drives, created on first use.</summary>
    private DriveStorage? _storage;

    /// <summary>Gets the worker factory.</summary>
    internal Func<Action<long, FolderView>, FolderFeed> CreateFeed { get; init; } = static publish => new(publish);

    /// <summary>Gets the current user's sync root discovery operation.</summary>
    internal Func<Tile[]> CloudFolders { get; init; } = OneDriveFolders.Discover;

    /// <summary>Gets or sets the shared Shell message decoder after first drive discovery.</summary>
    internal Func<nuint, nint, bool>? ReadRecycleChange { get; set; }

    /// <summary>Gets the currently displayed count without materializing the directory.</summary>
    private int ResultCount => State.Page == ShellPage.Files ? _files.Count : _model.Rows.Count;

    /// <summary>Gets the data for a visible row.</summary>
    /// <param name="index">Position in the active list.</param>
    /// <returns>The projected tile.</returns>
    internal Tile ResultAt(int index) => State.Page == ShellPage.Files ? _files.Row(index, _compact) : _model.Rows[index];

    /// <summary>Inverts a virtual list in place, preserving the caret and avoiding any file projection.</summary>
    /// <param name="list">The active extended-selection file list.</param>
    /// <param name="selected">Number of marked rows observed before capture.</param>
    internal unsafe void InvertFileSelection(nint list, int selected)
    {
        const uint GetCount = 0x18B;
        var total = (int)SendMessage(list, GetCount, 0, 0);
        if (selected <= 0 || selected >= total)
        {
            _ = SendMessage(list, SetSelection, selected == 0 ? 1U : 0U, -1);
            return;
        }

        Span<int> rows = selected <= MaximumItems ? stackalloc int[selected] : SelectionBuffer(selected);
        int read;
        fixed (int* indexes = rows)
        {
            read = (int)SendMessage(list, SelectedIndexes, (nuint)selected, (nint)indexes);
        }

        if (read == selected)
        {
            ComplementRows(list, rows);
        }
    }

    /// <summary>Shares one worker-side discovery with the launcher and all independent windows.</summary>
    internal void RefreshLocations()
    {
        if (!_locationChanges.HasObservers)
        {
            return;
        }

        _storage?.Reset();
        _locationChanges.OnNext(new(CloudFolders));
    }

    /// <summary>Changes location without synchronous disk access.</summary>
    /// <param name="path">Directory or the empty drive picker.</param>
    /// <param name="reload">Force a reread even if the same directory is still valid.</param>
    /// <param name="restoreSelection">Return from a menu to its original folder projection.</param>
    internal void Navigate(string path, bool reload = true, bool restoreSelection = false)
    {
        if (!restoreSelection)
        {
            _menuOrigin = default;
        }

        _compactCount = 1;
        _menuPaths = [];
        _menuFolders = [];
        _directory = path;
        _files.Badges?.Retire();
        _files = new("Opening folder…");
        SetText(_menuOrigin.Filter ?? string.Empty);
        _fileMode = string.Empty;
        State.Select(0);
        RequestFiles(reload);
        Refresh();
    }

    /// <summary>Attaches the same staging check to compact and standalone folder workers.</summary>
    /// <param name="publish">Snapshot delivery on the owning desktop.</param>
    /// <returns>A configured worker ready for startup.</returns>
    internal FolderFeed OpenFeed(Action<long, FolderView> publish)
    {
        var delivery = new FolderDelivery(Enqueue, publish);
        var feed = CreateFeed(delivery.Post);
        feed.Delivery = delivery;
        feed.Watch = _folderWatches.Subscribe;
        var omit = _omitStaging ??= name => name == Volatile.Read(ref _meter)?.StagingName;
        feed.Read = (path, order, hidden, limit, token) => FolderSnapshot.Read(path, order, hidden, limit, omit, token);
        return feed;
    }

    /// <summary>Applies only the active request on the window thread.</summary>
    /// <param name="revision">Worker revision.</param>
    /// <param name="view">Prepared snapshot.</param>
    /// <param name="token">Page lifetime.</param>
    internal void PublishFiles(long revision, FolderView view, CancellationToken token)
    {
        if (token.IsCancellationRequested || revision != _folderRevision || _fileMode.Length != 0 || _renamingFolder == view.Directory)
        {
            return;
        }

        var previous = _files;
        var retain = view.IsRefreshOf(previous, _folderPending);
        _folderPending = false;
        _files.Badges?.Retire();
        BindStorage(view);
        view.BindStatus(view.Places, IconsReady);
        var clear = _compactCount != 1;
        _files = view;
        if (retain)
        {
            _ = SendText(Edit, 0x1501, 1, FileCue);
            RefreshSelection(ListWindow, previous, view);
            ReadCompactSelection();
            ArrangePaging();
            return;
        }

        var origin = _menuOrigin;
        _menuOrigin = default;
        Refresh();
        if (origin.View is { } source && view.IsRefreshOf(source, false))
        {
            ApplySelection(ListWindow, source, view, _menuRows.AsSpan(0, origin.Count), origin.Count);
            ReadCompactSelection();
        }
        else if (clear)
        {
            SetCompactSelection(false);
        }
    }

    /// <summary>Replaces watcher rows without transferring a selection to an unrelated file.</summary>
    /// <param name="list">Virtual file list.</param>
    /// <param name="previous">Previous metadata.</param>
    /// <param name="view">Replacement metadata for the same folder.</param>
    internal unsafe void RefreshSelection(nint list, FolderView previous, FolderView view)
    {
        var count = Math.Clamp(SelectedFileCount(list), 0, previous.Count);
        Span<int> rows = count <= MaximumItems ? stackalloc int[count] : SelectionBuffer(count);
        int read;
        fixed (int* indexes = rows)
        {
            read = (int)SendMessage(list, SelectedIndexes, (nuint)count, (nint)indexes);
        }

        const uint GetTop = 0x18E;
        const uint SetTop = 0x197;
        var top = view.ScrollAnchor(previous, (int)SendMessage(list, GetTop, 0, 0), _selectionKeys);
        const uint GetCaretIndex = 0x19F;
        const uint GetAnchorIndex = 0x19D;
        var caret = (int)SendMessage(list, GetCaretIndex, 0, 0);
        var anchor = (int)SendMessage(list, GetAnchorIndex, 0, 0);

        // SelectFileRow restores both positions for the ordinary single-selection case.
        var followsSelection = read == 1 && rows[0] == caret && anchor == caret;
        ApplySelection(list, previous, view, rows, read);
        if (!followsSelection)
        {
            RestoreFocus(list, previous, view, caret, anchor);
        }

        if (top >= 0)
        {
            _ = SendMessage(list, SetTop, (nuint)top, 0);
        }
    }

    /// <summary>Reads a single selected index without relying on the caret.</summary>
    /// <param name="list">Extended ListBox.</param>
    /// <returns>Selected row or minus one.</returns>
    private static unsafe int SingleIndex(nint list)
    {
        var index = -1;
        _ = SendMessage(list, SelectedIndexes, 1, (nint)(&index));
        return index;
    }

    /// <summary>Captures a bounded immutable path snapshot before changing the list.</summary>
    /// <param name="list">Native file list.</param>
    /// <param name="view">Matching folder projection.</param>
    /// <param name="count">Selected row count.</param>
    /// <param name="includeLocations">Allow validated non-folder rows for read-only exports.</param>
    /// <returns>Paths in display order, or no paths for an invalid selection.</returns>
    private static unsafe string[] CapturePaths(nint list, FolderView view, int count, bool includeLocations = false)
    {
        if (count is < 1 or > MaximumItems)
        {
            return [];
        }

        int* indexes = stackalloc int[count];
        var read = (int)SendMessage(list, SelectedIndexes, (nuint)count, (nint)indexes);
        return read == count ? view.TransferPaths(new(indexes, count), includeLocations) : [];
    }

    /// <summary>Freezes a complete, bounded folder selection before navigation changes the view.</summary>
    /// <param name="list">The active file control.</param>
    /// <param name="view">The matching projection.</param>
    /// <returns>Paths in display order, or an empty array for unsupported selections.</returns>
    private static unsafe string[] SelectedFolders(nint list, FolderView view)
    {
        var count = SelectedFileCount(list);
        if (count is < 1 or > ExplorerTabs.TabLimit)
        {
            return [];
        }

        int* indexes = stackalloc int[count];
        var read = (int)SendMessage(list, SelectedIndexes, (nuint)count, (nint)indexes);
        return view.FolderPaths(new(indexes, count), read);
    }

    /// <summary>Sets the selected item and the starting point for range selection.</summary>
    /// <param name="list">Extended ListBox.</param>
    /// <param name="index">New position.</param>
    private static void SelectFileRow(nint list, int index)
    {
        const uint SetCaretIndex = 0x19E;
        const uint SetAnchorIndex = 0x19C;
        _ = SendMessage(list, SetSelection, 0, -1);
        _ = SendMessage(list, SetSelection, 1, index);
        _ = SendMessage(list, SetCaretIndex, (nuint)index, 0);
        _ = SendMessage(list, SetAnchorIndex, (nuint)index, 0);
    }

    /// <summary>Reads the native selection independently of the current caret.</summary>
    /// <param name="list">File list handle.</param>
    /// <returns>The number of marked rows.</returns>
    private static int SelectedFileCount(nint list) => (int)SendMessage(list, 0x190, 0, 0);

    /// <summary>Clears each contiguous run from the full list using full-width row indexes.</summary>
    /// <param name="list">The active extended-selection list.</param>
    /// <param name="rows">Ascending indexes returned by the control.</param>
    private static void ComplementRows(nint list, ReadOnlySpan<int> rows)
    {
        const uint SelectRange = 0x183;
        _ = SendMessage(list, SetRedraw, 0, 0);
        try
        {
            _ = SendMessage(list, SetSelection, 1, -1);
            for (var index = 0; index < rows.Length; index++)
            {
                var first = rows[index];
                while (index + 1 < rows.Length && rows[index + 1] == rows[index] + 1)
                {
                    index++;
                }

                // LB_SELITEMRANGEEX removes a range when the last index is supplied first.
                _ = SendMessage(list, SelectRange, (nuint)rows[index], first);
            }
        }
        finally
        {
            _ = SendMessage(list, SetRedraw, 1, 0);
            _ = InvalidateRect(list, 0, 0);
        }
    }

    /// <summary>Restores runs of selected rows with one message per contiguous range.</summary>
    /// <param name="list">Virtual list.</param>
    /// <param name="rows">Ascending current indexes.</param>
    private static void RestoreRanges(nint list, ReadOnlySpan<int> rows)
    {
        for (var index = 0; index < rows.Length; index++)
        {
            var first = rows[index];
            while (index + 1 < rows.Length && rows[index + 1] == rows[index] + 1)
            {
                index++;
            }

            SelectRun(list, first, rows[index]);
        }
    }

    /// <summary>Selects one nonempty run with full-width native indexes.</summary>
    /// <param name="list">Extended selection list.</param>
    /// <param name="first">First visible index.</param>
    /// <param name="last">Inclusive final index.</param>
    private static void SelectRun(nint list, int first, int last)
    {
        const uint SelectRange = 0x183;
        if (first == last)
        {
            _ = SendMessage(list, SetSelection, 1, first);
            return;
        }

        _ = SendMessage(list, SelectRange, (nuint)first, last);
    }

    /// <summary>Follows keyboard and range positions independently of the selected rows.</summary>
    /// <param name="list">Virtual folder list.</param>
    /// <param name="previous">Prior folder order.</param>
    /// <param name="view">Current folder order.</param>
    /// <param name="caret">Previously focused row, possibly unselected.</param>
    /// <param name="anchor">Starting row for Shift selection.</param>
    private void RestoreFocus(nint list, FolderView previous, FolderView view, int caret, int anchor)
    {
        const uint SetCaretIndex = 0x19E;
        const uint SetAnchorIndex = 0x19C;
        var focus = Map(caret);
        var start = anchor == caret ? focus : Map(anchor);
        if (focus >= 0)
        {
            _ = SendMessage(list, SetCaretIndex, (nuint)focus, 0);
        }

        if (start >= 0)
        {
            _ = SendMessage(list, SetAnchorIndex, (nuint)start, 0);
        }

        int Map(int index)
        {
            Span<int> row = [index];
            return view.Remap(previous, row, 1, _selectionKeys) == 1 ? row[0] : -1;
        }
    }

    /// <summary>Maps a captured selection into the published folder order.</summary>
    /// <param name="list">Virtual file list.</param>
    /// <param name="previous">Original projection.</param>
    /// <param name="view">Replacement projection.</param>
    /// <param name="rows">Selected indexes in ascending order.</param>
    /// <param name="read">Number of captured indexes.</param>
    private void ApplySelection(nint list, FolderView previous, FolderView view, Span<int> rows, int read)
    {
        const uint SetCount = 0x1A7;
        var retained = view.Remap(previous, rows, read, _selectionKeys);
        _ = SendMessage(list, SetSelection, 0, -1);
        _ = SendMessage(list, SetCount, (nuint)view.Count, 0);
        if (retained == 1)
        {
            SelectFileRow(list, rows[0]);
        }
        else
        {
            RestoreRanges(list, rows[..retained]);
        }

        _ = InvalidateRect(list, 0, 0);
    }

    /// <summary>Shift extends a single selection by kind. Plain activation inverts the view.</summary>
    /// <param name="list">Active file list.</param>
    /// <param name="view">Displayed folder projection.</param>
    private void ChangeFileSelection(nint list, FolderView view)
    {
        const int Shift = 0x10;
        var selected = SelectedFileCount(list);
        if (KeyState(Shift) >= 0)
        {
            InvertFileSelection(list, selected);
            return;
        }

        if (selected != 1)
        {
            return;
        }

        SelectMatchingFiles(list, view, MarkType);
    }

    /// <summary>Extends a single selection using the current filtered metadata.</summary>
    /// <param name="list">Active list.</param>
    /// <param name="view">Displayed folder projection.</param>
    /// <param name="command">File property to match.</param>
    private void SelectMatchingFiles(nint list, FolderView view, int command)
    {
        var selected = SingleIndex(list);
        var folders = view.CountVisibleFolders();
        if ((uint)selected < (uint)folders)
        {
            SelectRun(list, 0, folders - 1);
            return;
        }

        Span<int> rows = view.Count <= MaximumItems ? stackalloc int[view.Count] : SelectionBuffer(view.Count);
        var count = view.MatchingFiles(selected, rows, command);
        RestoreRanges(list, rows[..count]);
    }

    /// <summary>Grows index storage only when a selection exceeds both the stack and previous capacity.</summary>
    /// <param name="count">Number of selected rows in the current projection.</param>
    /// <returns>Scratch space for this synchronous list command.</returns>
    private Span<int> SelectionBuffer(int count)
    {
        const int GrowthFactor = 2;
        if (_selectionRows.Length < count)
        {
            _selectionRows = GC.AllocateUninitializedArray<int>(Math.Max(count, Math.Min(FolderSnapshot.DefaultLimit, _selectionRows.Length * GrowthFactor)));
        }

        return _selectionRows.AsSpan(0, count);
    }

    /// <summary>Updates all compact rows in one native call.</summary>
    /// <param name="select">Whether to select or clear the results.</param>
    private void SetCompactSelection(bool select)
    {
        _ = SendMessage(ListWindow, SetSelection, select ? 1U : 0U, -1);
        ReadCompactSelection();
    }

    /// <summary>Reflects only an unambiguous selection into the launcher's single index.</summary>
    private void ReadCompactSelection()
    {
        _compactCount = SelectedFileCount(ListWindow);
        if (_compactCount == 1)
        {
            State.Select(SingleIndex(ListWindow));
        }

        UpdateSelectionActions();
    }

    /// <summary>Starts and releases file-specific resources on page changes.</summary>
    /// <param name="page">New page.</param>
    private void FilePage(ShellPage page)
    {
        if (_feed is not null)
        {
            EndFiles();
            _ = ShowWindow(_virtualList, Hide);
            ListWindow = _launcherList;
            _ = ShowWindow(ListWindow, ShowWithoutActivation);
            ArrangeFileButtons();
        }

        if (page != ShellPage.Files)
        {
            return;
        }

        if (_virtualList == 0)
        {
            _launcherList = ListWindow;
            _virtualList = Child(Panel, FolderList, string.Empty, "ListBox", FileListStyle);
            _ = Child(Panel, UpButton, "Up");
            _ = Child(Panel, ViewButton, "View");
            _ = Child(Panel, FilesButton, "Actions");
            _ = Child(Panel, ExplorerButton, "Window");
            _ = Child(Panel, InvertButton, "Invert");
        }

        _ = ShowWindow(_launcherList, Hide);
        ListWindow = _virtualList;
        _folderLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _folderLifetime.Token;
        var feed = OpenFeed((revision, view) => PublishFiles(revision, view, token));
        _feed = feed;
        _compactLocations = _locationChanges.Subscribe(feed.SetLocations);
        _compactDrives = _driveChanges.Subscribe(RefreshCompactIndex);
        RefreshLocations();
        _ = Task.Run(() => feed.RunAsync(token), token);
        Navigate(_directory);
    }

    /// <summary>Releases directory data and the active subscription without waiting for IO.</summary>
    private void EndFiles()
    {
        _compactCount = 1;
        _menuPaths = [];
        _menuFolders = [];
        _compactLocations?.Dispose();
        _compactLocations = null;
        _compactDrives?.Dispose();
        _compactDrives = null;
        _feed?.Stop();
        _folderLifetime?.Cancel();
        _folderLifetime?.Dispose();
        _folderLifetime = null;
        _feed = null;
        ReleaseUnusedFileIcons();
        _selectionRows = [];
        _menuRows = [];
        _menuOrigin = default;
        _driveFilter = false;
        _fileMode = string.Empty;
        _files.Badges?.Retire();
        _files = new("Connected drives");
    }

    /// <summary>Attaches read-only drive details only to the published drive picker.</summary>
    /// <param name="view">Current desktop projection.</param>
    private void BindStorage(FolderView view)
    {
        if (!view.FirstDrive.HasValue)
        {
            return;
        }

        view.DeviceGeneration = _deviceGeneration;
        view.Storage = _storage ??= CreateStorage();
    }

    /// <summary>Registers once on first demand without delaying shell startup.</summary>
    /// <returns>Shared desktop-thread cache.</returns>
    private DriveStorage CreateStorage()
    {
        _recycleBin = Events.PackageEvents.WatchRecycleBin(Bar, RecycleMessage);
        ReadRecycleChange = _recycleBin.Consume;
        return new(Windows.DriveSpace.Read, Enqueue, IconsReady);
    }

    /// <summary>Consumes shared memory before scheduling a redraw, including queued messages at shutdown.</summary>
    /// <param name="message">Shell registration message.</param>
    /// <param name="word">Notification handle.</param>
    /// <param name="data">Source process identifier.</param>
    private void OnShellChange(uint message, nuint word, nint data)
    {
        if (message == PackagesMessage)
        {
            OnPackageChange(word, data);
        }
        else if (ReadRecycleChange?.Invoke(word, data) == true)
        {
            _storage!.Invalidate();
        }
    }

    /// <summary>Suspends a published directory or drive search, independent of the transfer size limit.</summary>
    private void RememberFolder()
    {
        _menuOrigin = default;
        if (_folderPending)
        {
            return;
        }

        if (!_files.IsIndexed && _files.Directory.Length == 0)
        {
            return;
        }

        var count = Math.Clamp(SelectedFileCount(ListWindow), 0, _files.Count);
        if (_menuRows.Length < count)
        {
            _menuRows = GC.AllocateUninitializedArray<int>(count);
        }

        var read = ReadIndexes(ListWindow, _menuRows.AsSpan(0, count)).Length;
        _menuOrigin = (_files, State.Query, read);
    }

    /// <summary>Responds to the reactive query signal.</summary>
    private void QueryChanged()
    {
        if (State.Page == ShellPage.Files)
        {
            if (_fileMode.Length == 0)
            {
                _menuOrigin = default;
                RequestFiles(false);
            }

            return;
        }

        Refresh();
    }

    /// <summary>Starts a cancellable projection.</summary>
    /// <param name="reload">Whether a new enumeration is required.</param>
    private void RequestFiles(bool reload)
    {
        _folderPending = true;
        var query = State.Query;
        _driveFilter = query is ['/', _, ..] && Drives is not null;
        if (_driveFilter)
        {
            StartDrives();
            _folderRevision = _feed!.Request(string.Empty, _order, _hidden, query[1..], reload, catalog: Drives);
            return;
        }

        _folderRevision = _feed!.Request(_directory, _order, _hidden, query, reload, _reverseOrder);
    }

    /// <summary>Installs a virtual item count without inserting or copying any filenames.</summary>
    private void FillFiles()
    {
        const uint SetCount = 0x1A7;
        const int CompactHeight = 32;
        _ = SendText(Edit, 0x1501, 1, FileCue);
        _ = SendMessage(ListWindow, SetFont, (nuint)_palette.Font, 0);
        _ = SendMessage(ListWindow, ItemHeight, 0, Px(_compact ? CompactHeight : Metrics.Row));
        _ = SendMessage(ListWindow, SetCount, (nuint)_files.Count, 0);
        MoveControl(ListWindow, _grid.Results);
        _ = EnableWindow(GetDlgItem(Panel, InvertButton), _fileMode.Length == 0 ? 1 : 0);
    }

    /// <summary>Aligns pointer controls with the result header.</summary>
    private void ArrangeFileButtons()
    {
        if (_virtualList == 0)
        {
            return;
        }

        const int Start = 86;
        const int CountSpace = 64;
        const int ButtonWidth = 80;
        const int Buttons = InvertButton - UpButton + 1;
        var row = _grid.PreviousPage;
        var left = _grid.Results.Left + Px(Start);
        var width = Math.Min(Px(ButtonWidth), (row.Left - left - Px(CountSpace)) / Buttons);
        for (var id = UpButton; id <= InvertButton; id++)
        {
            MoveControl(GetDlgItem(Panel, id), _feed is null ? default : row with { Left = left, Right = left + width });
            left += width;
        }
    }
}
