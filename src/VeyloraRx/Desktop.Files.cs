// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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

    /// <summary>Virtual list identifier.</summary>
    internal const int FolderList = 202;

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

    /// <summary>Show hidden entries.</summary>
    private bool _hidden;

    /// <summary>Use one line per entry.</summary>
    private bool _compact;

    /// <summary>Prevents applying a new query to a row from the previous view.</summary>
    private bool _folderPending;

    /// <summary>Active compact search across drives.</summary>
    private bool _driveFilter;

    /// <summary>Requested folder version.</summary>
    private long _folderRevision;

    /// <summary>Gets the worker factory.</summary>
    internal Func<Action<long, FolderView>, FolderFeed> CreateFeed { get; init; } = static publish => new(publish);

    /// <summary>Gets the current user's sync root discovery operation.</summary>
    internal Func<Tile[]> CloudFolders { get; init; } = OneDriveFolders.Discover;

    /// <summary>Gets the currently displayed count without materializing the directory.</summary>
    private int ResultCount => State.Page == ShellPage.Files ? _files.Count : _model.Rows.Count;

    /// <summary>Shares one worker-side discovery with the launcher and all independent windows.</summary>
    internal void RefreshLocations()
    {
        if (_feed is null && _explorers.Count == 0)
        {
            return;
        }

        var locations = new Lazy<Tile[]>(CloudFolders);
        _feed?.SetLocations(locations);
        foreach (var browser in _explorers.Values)
        {
            browser.SetLocations(locations);
        }
    }

    /// <summary>Changes location without synchronous disk access.</summary>
    /// <param name="path">Directory or the empty drive picker.</param>
    /// <param name="reload">Force a reread even if the same directory is still valid.</param>
    internal void Navigate(string path, bool reload = true)
    {
        _directory = path;
        _fileMode = string.Empty;
        _files.Badges?.Retire();
        _files = new("Opening folder…");
        SetText(string.Empty);
        State.Select(0);
        RequestFiles(reload);
        Refresh();
    }

    /// <summary>Applies only the active request on the window thread.</summary>
    /// <param name="revision">Worker revision.</param>
    /// <param name="view">Prepared snapshot.</param>
    /// <param name="token">Page lifetime.</param>
    internal void PublishFiles(long revision, FolderView view, CancellationToken token)
    {
        if (token.IsCancellationRequested || revision != _folderRevision || _fileMode.Length != 0)
        {
            return;
        }

        _folderPending = false;
        _files.Badges?.Retire();
        view.BindStatus(view.Places, IconsReady);
        _files = view;
        Refresh();
    }

    /// <summary>Gets the data for a visible row.</summary>
    /// <param name="index">Position in the active list.</param>
    /// <returns>The projected tile.</returns>
    private Tile ResultAt(int index) => State.Page == ShellPage.Files ? _files.Row(index, _compact) : _model.Rows[index];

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
            const uint VirtualStyle = 0x50212111;
            _launcherList = ListWindow;
            _virtualList = Child(Panel, FolderList, string.Empty, "ListBox", VirtualStyle);
            _ = Child(Panel, UpButton, "Up");
            _ = Child(Panel, ViewButton, "View");
            _ = Child(Panel, FilesButton, "Actions");
            _ = Child(Panel, ExplorerButton, "Window");
        }

        _ = ShowWindow(_launcherList, Hide);
        ListWindow = _virtualList;
        _folderLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _folderLifetime.Token;
        var feed = CreateFeed((revision, view) => Enqueue(() => PublishFiles(revision, view, token)));
        _feed = feed;
        RefreshLocations();
        _ = Task.Run(() => feed.RunAsync(token), token);
        Navigate(_directory);
    }

    /// <summary>Releases directory data and the active subscription without waiting for IO.</summary>
    private void EndFiles()
    {
        _folderLifetime?.Cancel();
        _folderLifetime?.Dispose();
        _folderLifetime = null;
        _feed = null;
        _driveFilter = false;
        _fileMode = string.Empty;
        _files.Badges?.Retire();
        _files = new("Connected drives");
    }

    /// <summary>Responds to the reactive query signal.</summary>
    private void QueryChanged()
    {
        if (State.Page == ShellPage.Files)
        {
            if (_fileMode.Length == 0)
            {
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

        _folderRevision = _feed!.Request(_directory, _order, _hidden, query, reload);
    }

    /// <summary>Installs a virtual item count without inserting or copying any filenames.</summary>
    private void FillFiles()
    {
        const uint SetCount = 0x1A7;
        const int CompactHeight = 32;
        _ = SendText(Edit, 0x1501, 1, _files.Cue);
        _ = SendMessage(ListWindow, SetFont, (nuint)_palette.Font, 0);
        _ = SendMessage(ListWindow, ItemHeight, 0, Px(_compact ? CompactHeight : Metrics.Row));
        _ = SendMessage(ListWindow, SetCount, (nuint)_files.Count, 0);
        MoveControl(ListWindow, _grid.Results);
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
        const int Buttons = 4;
        var row = _grid.PreviousPage;
        var left = _grid.Results.Left + Px(Start);
        var width = Math.Min(Px(ButtonWidth), (row.Left - left - Px(CountSpace)) / Buttons);
        for (var id = UpButton; id <= ExplorerButton; id++)
        {
            MoveControl(GetDlgItem(Panel, id), _feed is null ? default : row with { Left = left, Right = left + width });
            left += width;
        }
    }
}
