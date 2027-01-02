// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Routes file list context commands without replacing the current projection.</summary>
internal sealed partial class Desktop
{
    /// <summary>Windows context request from a child control.</summary>
    internal const uint FileContextMessage = 0x007B;

    /// <summary>Mark the entire visible projection.</summary>
    internal const int MarkAll = 1;

    /// <summary>Remove the current marks.</summary>
    internal const int MarkNone = 2;

    /// <summary>Select only visible files.</summary>
    internal const int MarkFiles = 3;

    /// <summary>Select only visible folders.</summary>
    internal const int MarkFolders = 4;

    /// <summary>Extend a selection by final extension or folder kind.</summary>
    internal const int MarkType = 5;

    /// <summary>Open the single selected file or folder.</summary>
    internal const int OpenItem = 6;

    /// <summary>Open the parent in an independent Explorer window.</summary>
    internal const int OpenLocation = 7;

    /// <summary>Select files of the same byte length.</summary>
    internal const int MarkSize = 32;

    /// <summary>Select files with matching Windows attributes.</summary>
    internal const int MarkAttributes = 33;

    /// <summary>Open the registered Windows File Explorer Options.</summary>
    internal const int FolderOptions = 34;

    /// <summary>Open the registered Windows Indexing Options.</summary>
    internal const int IndexingOptions = 35;

    /// <summary>Create a native shortcut alongside the selected file or folder.</summary>
    internal const int CreateShortcut = 36;

    /// <summary>Displays Windows Properties for the open directory.</summary>
    internal const int FolderProperties = 37;

    /// <summary>Creates links in the current folder from staged or clipboard paths.</summary>
    internal const int PasteShortcut = 38;

    /// <summary>Open the containing folder in a separate tab of this Explorer window.</summary>
    internal const int LocationTab = 50;

    /// <summary>Whether compact Files requests cached previews.</summary>
    private bool _compactThumbnails = true;

    /// <summary>Prevents a second context request from changing selection during native tracking.</summary>
    private bool _trackingFileMenu;

    /// <summary>Rejects late command delivery even when Windows has already dismissed the menu.</summary>
    private bool _fileMenuCancelled;

    /// <summary>Gets the native menu allocator.</summary>
    internal Func<nint> CreateFileMenu { get; init; } = CreatePopupMenu;

    /// <summary>Gets the synchronous desktop menu tracker.</summary>
    internal Func<nint, uint, int, int, nint, nint, int> TrackFileMenu { get; init; } = TrackPopupMenuEx;

    /// <summary>Gets a value indicating whether a stable folder projection owns the launcher list.</summary>
    private bool CompactMenuReady => State.Page == ShellPage.Files && !_folderPending && _fileMode.Length == 0;

    /// <summary>Captures the exact child name and kind for the destination folder worker.</summary>
    /// <param name="row">Item with a verified parent.</param>
    /// <param name="hidden">Original hidden item visibility.</param>
    /// <returns>The destination directory and requested selection.</returns>
    private static (string Parent, FolderFocus Focus) LocationOf(in Tile row, bool hidden)
    {
        var path = Path.TrimEndingDirectorySeparator(row.Target);
        return (Path.GetDirectoryName(path)!, new(Path.GetFileName(path), row.Verb == BrowseItem, hidden));
    }

    /// <summary>Offers open commands only for a single valid target.</summary>
    /// <param name="menu">Owned menu.</param>
    /// <param name="single">Single selected row or default.</param>
    /// <param name="freeTabs">Available tab slots in the originating window.</param>
    private static void AppendOpenCommands(nint menu, in Tile single, int freeTabs)
    {
        if (!CanShowProperties(single))
        {
            return;
        }

        _ = AppendMenu(menu, 0, OpenItem, "&Open\tEnter");
        if (!Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(single.Target.AsSpan())).IsEmpty)
        {
            _ = AppendMenu(menu, 0, OpenLocation, "Open file &location");
            if (freeTabs > 0)
            {
                _ = AppendMenu(menu, 0, LocationTab, "Open file location in new tab");
            }
        }

        if (single.Verb == FileItem)
        {
            _ = AppendMenu(menu, 0, (nuint)FilePart.OpenWith, "Open &with…");
        }
    }

    /// <summary>Offers only navigation commands that can open the entire selection.</summary>
    /// <param name="menu">Native context menu.</param>
    /// <param name="view">Stable projection.</param>
    /// <param name="rows">Captured list indexes.</param>
    /// <param name="freeTabs">Available tab slots.</param>
    private static void AppendFolderNavigation(nint menu, FolderView view, ReadOnlySpan<int> rows, int freeTabs)
    {
        if (!view.CanOpenFolders(rows))
        {
            return;
        }

        if (rows.Length <= freeTabs)
        {
            _ = AppendMenu(menu, 0, (nuint)FilePart.FolderTabs, "Open in new tabs\tCtrl+Enter");
        }

        _ = AppendMenu(menu, 0, (nuint)FilePart.FolderWindow, "Open in new window\tShift+Enter");
    }

    /// <summary>Reads bounded native indexes without allocating paths or retaining filenames.</summary>
    /// <param name="list">Virtual list.</param>
    /// <param name="rows">Selected index storage.</param>
    /// <returns>Indexes available in the captured selection.</returns>
    private static unsafe ReadOnlySpan<int> ReadIndexes(nint list, Span<int> rows)
    {
        fixed (int* buffer = rows)
        {
            var count = (int)SendMessage(list, SelectedIndexes, (nuint)rows.Length, (nint)buffer);
            return rows[..Math.Max(0, count)];
        }
    }

    /// <summary>Positions keyboard requests at the caret and selects a pointer target outside the current batch.</summary>
    /// <param name="list">Virtual list.</param>
    /// <param name="data">Packed screen position or minus one.</param>
    /// <param name="count">Displayed row count.</param>
    /// <param name="grid">Whether this list uses icon columns.</param>
    /// <returns>Screen anchor.</returns>
    private static (int X, int Y) ContextAnchor(nint list, nint data, int count, bool grid)
    {
        const int WordBits = 16;
        const int CoordinateBits = 32;
        const uint GetTopIndex = 0x18E;
        const uint GetItemHeight = 0x1A1;
        const uint GetCaretIndex = 0x19F;
        const uint GetSelected = 0x187;
        var first = (int)SendMessage(list, GetTopIndex, 0, 0);
        var height = (int)SendMessage(list, GetItemHeight, 0, 0);
        if (data == -1)
        {
            _ = GetWindowRect(list, out var bounds);
            var caret = (int)SendMessage(list, GetCaretIndex, 0, 0);
            var half = height >> 1;
            var cell = ExplorerWindow.CellBounds(list, caret);
            return (bounds.Left + cell.Left + half, Math.Min(bounds.Top + Math.Max(0, cell.Top) + half, bounds.Bottom));
        }

        var x = (short)data;
        var y = (short)(data >> WordBits);
        var point = (uint)(int)x | ((long)y << CoordinateBits);
        _ = MapWindowPoints(0, list, ref point, 1);
        _ = GetClientRect(list, out var client);
        var row = grid ? ExplorerWindow.GridIndex(list, point, first) : ExplorerWindow.DropIndex(point, client, first, height);
        if ((uint)row >= (uint)count)
        {
            _ = SendMessage(list, SetSelection, 0, -1);
        }
        else if (SendMessage(list, GetSelected, (nuint)row, 0) <= 0)
        {
            SelectFileRow(list, row);
        }

        return (x, y);
    }

    /// <summary>Offers group selection only for a directory projection.</summary>
    /// <param name="menu">Native context menu.</param>
    /// <param name="view">Current projection.</param>
    /// <param name="selected">Selected row count.</param>
    /// <param name="file">Whether a single file is selected.</param>
    private static void AppendGroupCommands(nint menu, FolderView view, int selected, bool file)
    {
        if (view.Directory.Length == 0)
        {
            return;
        }

        var folders = view.CountVisibleFolders();
        _ = AppendMenu(menu, folders == view.Count ? 1U : 0U, MarkFiles, "Select files only");
        _ = AppendMenu(menu, folders == 0 ? 1U : 0U, MarkFolders, "Select folders only");
        _ = AppendMenu(menu, selected == 1 ? 0U : 1U, MarkType, $"Select same t&ype\tCtrl+Shift+{FileGestureBindings.Invert}");
        var disabled = file ? 0U : 1U;
        _ = AppendMenu(menu, disabled, MarkSize, "Select same size");
        _ = AppendMenu(menu, disabled, MarkAttributes, "Select same attributes");
    }

    /// <summary>Identifies shell handoffs that do not target the selected rows.</summary>
    /// <param name="command">Validated menu entry.</param>
    /// <returns>Whether the command opens a Windows dialog.</returns>
    private static bool IsFileOption(int command) => command is FolderOptions or IndexingOptions or FolderProperties;

    /// <summary>Checks for local link creation without invoking the selected target.</summary>
    /// <param name="command">Menu selection.</param>
    /// <returns>Whether to dispatch a link operation.</returns>
    private static bool IsLinkCommand(int command) => command is CreateShortcut or PasteShortcut;

    /// <summary>Determines whether the popup command still needs dispatch after selection handling.</summary>
    /// <param name="command">Validated menu command.</param>
    /// <returns>Whether the action belongs to the active surface.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsFileAction(int command) =>
        command > OpenItem && command is not (MarkSize or MarkAttributes or (int)FilePart.Invert);

    /// <summary>Bounds native selection capture for the menu and Alt+Enter.</summary>
    /// <param name="selected">Live list selection count.</param>
    /// <returns>Whether the selection fits a single handoff.</returns>
    private static bool CanInspectSelection(int selected) => selected is >= 1 and <= MaximumItems;

    /// <summary>Marks a contiguous group using the sorted folder boundary.</summary>
    /// <param name="list">File list.</param>
    /// <param name="command">Folder or file selection.</param>
    /// <param name="view">Revalidated projection.</param>
    private static void SelectGroup(nint list, int command, FolderView view)
    {
        var boundary = view.CountVisibleFolders();
        _ = SendMessage(list, SetSelection, 0, -1);
        if (command == MarkFiles)
        {
            SelectRun(list, boundary, view.Count - 1);
        }
        else
        {
            SelectRun(list, 0, boundary - 1);
        }
    }

    /// <summary>Cancels pending drags and file menus before yielding Windows input or clearing session data.</summary>
    private void CancelFileInput()
    {
        foreach (var browser in _explorers.Values)
        {
            browser.InterruptDrag();
        }

        if (!_trackingFileMenu || _fileMenuCancelled)
        {
            return;
        }

        _fileMenuCancelled = true;
        _ = EndMenu();
    }

    /// <summary>Ends modal input before posting shutdown to the outer message pump.</summary>
    private void QuitDesktop()
    {
        CancelFileInput();
        PostQuitMessage(0);
    }

    /// <summary>Honours a guard request even when its window notification is behind the input event.</summary>
    /// <returns>Whether the pending action must be discarded.</returns>
    private bool CheckFileReveal()
    {
        if (!RevealPending)
        {
            return false;
        }

        Reveal();
        return true;
    }

    /// <summary>Checks that another menu or a pending Windows reveal does not own input.</summary>
    /// <returns>Whether a new popup can be shown.</returns>
    private bool CanTrackContext() => !_trackingFileMenu && !CheckFileReveal();

    /// <summary>Uses a private return value so the popup never posts a delayed toolbar command.</summary>
    /// <param name="owner">Parent frame.</param>
    /// <param name="list">File list.</param>
    /// <param name="data">Context position.</param>
    /// <param name="view">Displayed folder snapshot.</param>
    /// <param name="browser">Standalone window for view and sort options.</param>
    /// <returns>Chosen command or zero.</returns>
    private int FilePopup(nint owner, nint list, nint data, ref FolderView view, ExplorerWindow? browser = null)
    {
        if (!CanTrackContext())
        {
            return 0;
        }

        var menu = CreateFileMenu();
        if (menu == 0)
        {
            return 0;
        }

        try
        {
            var (x, y) = ContextAnchor(list, data, view.Count, browser is { ColumnWidth: > 0 });
            var selected = SelectedFileCount(list);
            Span<int> before = stackalloc int[Math.Clamp(selected, 0, MaximumItems)];
            var captured = ReadIndexes(list, before);
            BuildFileMenu(menu, view, selected, captured, browser);
            var command = TrackContext(menu, x, y, owner);
            if (command == 0)
            {
                return 0;
            }

            Span<int> after = stackalloc int[Math.Clamp(selected, 0, MaximumItems)];
            var current = browser?.MenuView ?? _files;
            if (!MenuTargetsSurvive(view, current, before, captured.Length))
            {
                return 0;
            }

            if (selected != SelectedFileCount(list) || !captured.SequenceEqual(ReadIndexes(list, after)))
            {
                return 0;
            }

            view = current;
            return command;
        }
        finally
        {
            _ = DestroyMenu(menu);
        }
    }

    /// <summary>Maps the original selection onto a refresh of the same location.</summary>
    /// <param name="previous">Projection when the menu opened.</param>
    /// <param name="current">Projection on return from native tracking.</param>
    /// <param name="rows">Selected indexes, remapped in place.</param>
    /// <param name="count">Captured selection length.</param>
    /// <returns>Whether every selected target remains available.</returns>
    private bool MenuTargetsSurvive(FolderView previous, FolderView current, Span<int> rows, int count) =>
        ReferenceEquals(previous, current) || (current.IsRefreshOf(previous, false) && current.Remap(previous, rows, count, _selectionKeys) == count);

    /// <summary>Tracks one native popup and discards commands after emergency reveal or cancellation.</summary>
    /// <param name="menu">Popup handle.</param>
    /// <param name="x">Screen column.</param>
    /// <param name="y">Screen row.</param>
    /// <param name="owner">Owning surface.</param>
    /// <returns>Enabled command or zero.</returns>
    private int TrackContext(nint menu, int x, int y, nint owner)
    {
        const uint ReturnCommand = 0x182;
        const uint Unavailable = 0x3;
        _fileMenuCancelled = false;
        _trackingFileMenu = true;
        try
        {
            var command = TrackFileMenu(menu, ReturnCommand, x, y, owner, 0);
            return CheckFileReveal() || _fileMenuCancelled || (GetMenuState(menu, (uint)command, 0) & Unavailable) != 0 ? 0 : command;
        }
        finally
        {
            _trackingFileMenu = false;
        }
    }

    /// <summary>Builds one menu for both file surfaces.</summary>
    /// <param name="menu">Owned popup.</param>
    /// <param name="view">Captured projection.</param>
    /// <param name="selected">Native selection count.</param>
    /// <param name="rows">Bounded selected indexes.</param>
    /// <param name="browser">Standalone window for presentation commands.</param>
    private void BuildFileMenu(nint menu, FolderView view, int selected, ReadOnlySpan<int> rows, ExplorerWindow? browser)
    {
        const uint Separator = 0x800;
        var single = rows.Length == 1 ? view.Row(rows[0], true) : default;
        var disabled = CanInspectSelection(selected) ? 0U : 1U;
        var freeTabs = browser?.FreeTabs ?? 0;
        AppendOpenCommands(menu, single, freeTabs);
        AppendFolderNavigation(menu, view, rows, freeTabs);
        AppendEditCommands(menu, view, disabled, rows.Length);
        _ = AppendMenu(menu, disabled, (nuint)FilePart.CopyPath, $"Copy as pat&h\tCtrl+Shift+{FileGestureBindings.Copy}");
        _ = AppendMenu(menu, Separator, 0, string.Empty);
        _ = AppendMenu(menu, 0, MarkAll, $"Select &all\tCtrl+{FileGestureBindings.Select}");
        _ = AppendMenu(menu, 0, MarkNone, $"Select &none\tCtrl+Shift+{FileGestureBindings.Select}");
        AppendGroupCommands(menu, view, selected, single.Verb == FileItem);
        _ = AppendMenu(menu, 0, (nuint)FilePart.Invert, $"&Invert selection\tCtrl+{FileGestureBindings.Invert}");
        _ = AppendMenu(menu, Separator, 0, string.Empty);
        AppendLocationCommands(menu, view, browser);
        _ = AppendMenu(menu, 0, FolderOptions, "File Explorer &Options…");
        _ = AppendMenu(menu, 0, IndexingOptions, "&Indexing Options…");
        _ = AppendMenu(menu, 0, (nuint)FilePart.Refresh, "&Refresh");
        _ = AppendMenu(menu, 0, (nuint)FilePart.Windows, "Show in Windows &Explorer");
        _ = AppendMenu(menu, disabled, (nuint)FilePart.Properties, "P&roperties\tAlt+Enter");
    }

    /// <summary>Builds location-specific actions from the published list.</summary>
    /// <param name="menu">Parent menu.</param>
    /// <param name="view">Current projection.</param>
    /// <param name="browser">Standalone owner, if present.</param>
    private void AppendLocationCommands(nint menu, FolderView view, ExplorerWindow? browser)
    {
        if (browser is not null)
        {
            browser.AppendPresentationMenus(menu);
        }
        else if (view.Directory.Length > 0 || view.IsIndexed)
        {
            Choice(menu, ViewThumbnails, ThumbnailLabel, _compactThumbnails);
            AppendFilters(menu, State.Query, view.IsIndexed ? 1 : 0);
        }

        if (view.Directory.Length > 0)
        {
            _ = AppendMenu(menu, 0, FolderProperties, "Current folder properties");
        }
    }

    /// <summary>Removes the compact drive-search prefix before evaluating predicates.</summary>
    /// <param name="view">Published search scope.</param>
    /// <returns>Current search expression.</returns>
    private string CompactExpression(FolderView view) => view.IsIndexed ? State.Query[1..] : State.Query;

    /// <summary>Updates the compact edit while retaining its search scope.</summary>
    /// <param name="view">Published search scope.</param>
    /// <param name="command">Selected filter command.</param>
    private void ChangeCompactFilter(FolderView view, int command)
    {
        var query = ChangeFilter(CompactExpression(view), command);
        SetText(view.IsIndexed && query.Length > 0 ? $"/{query}" : query);
    }

    /// <summary>Offers destination operations only for a real folder.</summary>
    /// <param name="menu">Native menu.</param>
    /// <param name="view">Current list projection.</param>
    /// <param name="disabled">Selection availability flag.</param>
    /// <param name="count">Captured row count.</param>
    private void AppendEditCommands(nint menu, FolderView view, uint disabled, int count)
    {
        var writable = view.Directory.Length > 0 && _operation is null;
        if (writable)
        {
            _ = AppendMenu(menu, disabled, (nuint)FilePart.Cut, $"Cu&t\tCtrl+{FileGestureBindings.Cut}");
        }

        if (writable || CanCopyIndexed(view))
        {
            _ = AppendMenu(menu, disabled, (nuint)FilePart.Copy, $"&Copy\tCtrl+{FileGestureBindings.Copy}");
        }

        if (!writable)
        {
            return;
        }

        _ = AppendMenu(menu, 0, (nuint)FilePart.Paste, $"&Paste here\tCtrl+{FileGestureBindings.Paste}");
        _ = AppendMenu(menu, 0, PasteShortcut, "Paste shortcuts");
        _ = AppendMenu(menu, count == 1 ? 0U : 1U, (nuint)FilePart.Rename, "Rena&me…");
        _ = AppendMenu(menu, disabled, CreateShortcut, count > 1 ? "Create shortcuts" : "Create shortcut");
        _ = AppendMenu(menu, disabled, (nuint)FilePart.Zip, "Compress to &ZIP…");
        _ = AppendMenu(menu, 0, (nuint)FilePart.New, "New &folder…");
        _ = AppendMenu(menu, 0, (nuint)FilePart.NewText, "New te&xt document…");
        _ = AppendMenu(menu, 0, (nuint)FilePart.NewBitmap, "New &bitmap image…");
    }

    /// <summary>Opens a validated item's parent without launching the item or reading it on the UI thread.</summary>
    /// <param name="row">The single selection revalidated after menu tracking.</param>
    /// <param name="hidden">Hidden item visibility of the originating view.</param>
    /// <returns>Empty on success, otherwise a window creation error.</returns>
    private string ShowLocation(in Tile row, bool hidden)
    {
        var (parent, focus) = LocationOf(row, hidden);
        return OpenFolderWindow([parent], focus);
    }

    /// <summary>Uses registered Windows destinations after validating the captured menu.</summary>
    /// <param name="command">Options command.</param>
    /// <param name="owner">Windows dialog owner.</param>
    /// <param name="view">Current directory projection.</param>
    /// <returns>Empty on success or a handoff error.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string OpenFileOptions(int command, nint owner, FolderView view) => command switch
    {
        FolderProperties => ShowItemProperties(owner, new(view.Directory, BrowseItem, view.Directory)),
        FolderOptions => OpenShellPlace("panel-folder-options"),
        _ => OpenShellPlace("panel-indexing-options"),
    };

    /// <summary>Applies commands only after the caller validates the projection following the modal loop.</summary>
    /// <param name="list">File list.</param>
    /// <param name="command">Returned command.</param>
    /// <param name="view">Revalidated folder projection.</param>
    private void ApplyMarks(nint list, int command, FolderView view)
    {
        if (command is MarkAll or MarkNone)
        {
            _ = SendMessage(list, SetSelection, command == MarkAll ? 1U : 0U, -1);
        }
        else if (command is MarkFiles or MarkFolders)
        {
            SelectGroup(list, command, view);
        }
        else if (command is MarkType or MarkSize or MarkAttributes)
        {
            SelectMatchingFiles(list, view, command);
        }
        else if (command == (int)FilePart.Invert)
        {
            InvertFileSelection(list, SelectedFileCount(list));
        }
    }

    /// <summary>Snapshots the active selection or borrows the pending batch without consuming a cut.</summary>
    /// <param name="command">Shortcut action selected in the popup.</param>
    /// <param name="owner">Window for clipboard access.</param>
    /// <param name="list">Source of a sibling selection.</param>
    /// <param name="view">Revalidated target folder.</param>
    private void CreateLinks(int command, nint owner, nint list, FolderView view)
    {
        var paths = command switch
        {
            CreateShortcut => CapturePaths(list, view, SelectedFileCount(list)),
            _ when UseWindowsClipboard() => ReadFileClipboard(owner),
            _ => _transfer,
        };
        if (paths.Length == 0)
        {
            _model.AddAlert("Select or copy up to 1,024 files or folders to create shortcuts.");
            return;
        }

        StartTransfer(ShortcutAction, paths, view.Directory, string.Empty);
    }

    /// <summary>Handles a launcher list request while the Files page is active.</summary>
    /// <param name="data">Context position.</param>
    private void CompactContext(nint data)
    {
        if (!CompactMenuReady)
        {
            return;
        }

        var view = _files;
        var command = FilePopup(Panel, ListWindow, data, ref view);
        if (!CompactMenuReady || !ReferenceEquals(view, _files))
        {
            return;
        }

        if (IsFileOption(command))
        {
            CompleteHandoff(OpenFileOptions(command, Bar, view));
            return;
        }

        if (command == ViewThumbnails)
        {
            _compactThumbnails = !_compactThumbnails;
            _ = InvalidateRect(Panel, 0, 0);
            _ = InvalidateRect(ListWindow, 0, 0);
            return;
        }

        if (IsFilter(command))
        {
            ChangeCompactFilter(view, command);
            return;
        }

        ApplyCompactSelection(view, command);
    }

    /// <summary>Applies selection changes before dispatching actions on the resulting rows.</summary>
    /// <param name="view">Revalidated folder projection.</param>
    /// <param name="command">Tracked menu command.</param>
    private void ApplyCompactSelection(FolderView view, int command)
    {
        ApplyMarks(ListWindow, command, view);
        ReadCompactSelection();
        try
        {
            if (IsLinkCommand(command))
            {
                CreateLinks(command, Panel, ListWindow, view);
            }
            else if (command == OpenItem)
            {
                ActivateFileRow(CurrentRow);
            }
            else if (command == OpenLocation)
            {
                CompleteHandoff(ShowLocation(CurrentRow, _hidden));
            }
            else if (IsFileAction(command))
            {
                CompactPopupAction((FilePart)command);
            }
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            CompleteHandoff(error.Message);
        }
    }

    /// <summary>Uses existing transfers and name prompts after validating the captured view.</summary>
    /// <param name="part">Enabled menu action.</param>
    private void CompactPopupAction(FilePart part)
    {
        if (part == FilePart.FolderWindow)
        {
            CompleteHandoff(OpenFolderWindow(CompactFolders()));
            return;
        }

        if (part == FilePart.Refresh)
        {
            RememberFolder();
            _icons.RefreshImages(_files.Directory);
            RefreshLocations();
            RequestFiles(true);
            return;
        }

        if (part == FilePart.Paste)
        {
            PasteCompactSelection();
            return;
        }

        CaptureCompactSelection(true);
        if (part == FilePart.Windows)
        {
            OpenWindowsExplorer(true);
            return;
        }

        if (part is FilePart.Copy or FilePart.Cut)
        {
            StagePaths(Panel, _menuPaths.Length > 0 ? _menuPaths : [_fileSelection.Target], part == FilePart.Cut);
            return;
        }

        FileCommand(part switch
        {
            FilePart.New => "new",
            FilePart.NewText => NewTextAction,
            FilePart.NewBitmap => NewBitmapAction,
            FilePart.Zip => ZipAction,
            FilePart.Rename => RenameAction,
            FilePart.OpenWith => OpenWithAction,
            FilePart.CopyPath => CopyPathAction,
            _ => PropertiesAction,
        });
    }

    /// <summary>Standalone list routing.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Gets the projection currently owning native list indexes after menu tracking.</summary>
        internal FolderView MenuView => _view;

        /// <summary>Gets a value indicating whether the current tab can accept list commands.</summary>
        private bool BrowserMenuReady => !_owner.IsClosed && !_pending && _mode.Length == 0;

        /// <summary>Rejects commands for a tab replaced during menu tracking.</summary>
        /// <param name="data">Context position.</param>
        private void BrowserContext(nint data)
        {
            if (!BrowserMenuReady)
            {
                return;
            }

            var view = _view;
            var command = _host.FilePopup(Window, _list, data, ref view, this);
            if (!BrowserMenuReady || !ReferenceEquals(view, _view))
            {
                return;
            }

            if (command is >= ExplorerTabBindings.New and <= ExplorerTabBindings.CloseOthers)
            {
                if (_tabs.CanRun(command))
                {
                    RunTabCommand(command);
                }

                return;
            }

            if (IsFileOption(command))
            {
                _status = _host.OpenFileOptions(command, Window, view);
                Repaint();
                return;
            }

            ApplyListCommand(command, view);
        }

        /// <summary>Applies selection changes before running the chosen list action.</summary>
        /// <param name="command">Validated menu result.</param>
        /// <param name="view">Original projection retained throughout menu tracking.</param>
        private void ApplyListCommand(int command, FolderView view)
        {
            _host.ApplyMarks(_list, command, view);
            ReadSelection();
            Repaint();
            if (IsLinkCommand(command))
            {
                _host.CreateLinks(command, Window, _list, view);
            }
            else if (command == OpenItem)
            {
                OpenSelected();
            }
            else if (command == LocationTab)
            {
                var (parent, focus) = LocationOf(Selected, _hidden);
                _ = _tabs.AddFolders([parent]);
                Navigate(focus);
            }
            else if (command == OpenLocation)
            {
                _status = _host.ShowLocation(Selected, _hidden);
                Repaint();
            }
            else if (IsFileAction(command))
            {
                ApplyPopupCommand(command);
            }
        }
    }
}
