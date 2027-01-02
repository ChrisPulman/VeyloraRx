// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Hosts modeless file browser windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Manages one modeless browser on the desktop thread.</summary>
    internal sealed partial class ExplorerWindow : IDisposable
    {
        /// <summary>Native footer command for the shared file transfer.</summary>
        internal const int CancelTransferButton = 206;

        /// <summary>Editable location or file name.</summary>
        private const int Address = 204;

        /// <summary>Hidden file switch.</summary>
        private const int Exposure = 205;

        /// <summary>Shared services.</summary>
        private readonly Desktop _host;

        /// <summary>Window lifetime.</summary>
        private readonly CancellationTokenSource _stop = new();

        /// <summary>Independent navigation history.</summary>
        private readonly ExplorerTabs _tabs = new();

        /// <summary>Native frame.</summary>
        private readonly OwnedWindow _owner;

        /// <summary>Native hover descriptions for browser controls.</summary>
        private readonly ExplorerTooltips _tooltips;

        /// <summary>Materialized buttons and their last placements.</summary>
        private readonly (nint Handle, NativeRect Bounds)[] _buttons = new (nint Handle, NativeRect Bounds)[FilePart.End - FilePart.Back];

        /// <summary>Shared local sync locations.</summary>
        private Tile[] _places = [];

        /// <summary>Last physical client size.</summary>
        private NativeRect _client;

        /// <summary>Window subscription to cloud location changes.</summary>
        private IDisposable? _locationsSubscription;

        /// <summary>Window subscription to drive changes.</summary>
        private IDisposable? _drivesSubscription;

        /// <summary>Icon cache invalidation subscription.</summary>
        private IDisposable? _iconsSubscription;

        /// <summary>Transfer footer subscription.</summary>
        private IDisposable? _progressSubscription;

        /// <summary>Folder refresh subscription after a transfer.</summary>
        private IDisposable? _completionSubscription;

        /// <summary>Current directory observer.</summary>
        private FolderFeed? _feed;

        /// <summary>DPI-specific resources.</summary>
        private Palette _colors;

        /// <summary>Current geometry.</summary>
        private ExplorerLayout _layout = null!;

        /// <summary>Published rows.</summary>
        private FolderView _view = new("Opening…");

        /// <summary>Query box.</summary>
        private nint _edit;

        /// <summary>Path editor.</summary>
        private nint _address;

        /// <summary>Virtual file list.</summary>
        private nint _list;

        /// <summary>Suppresses the synchronous edit notification while restoring tab text.</summary>
        private bool _restoringFilter;

        /// <summary>Active entry action.</summary>
        private string _mode = string.Empty;

        /// <summary>Footer text.</summary>
        private string _status = string.Empty;

        /// <summary>Captured rename target.</summary>
        private string _renameSource = string.Empty;

        /// <summary>Frozen archive selection while the name is being edited.</summary>
        private string[] _zipSources = [];

        /// <summary>Sort column.</summary>
        private FolderOrder _order;

        /// <summary>Reverse the field default.</summary>
        private bool _reverse;

        /// <summary>Include hidden files.</summary>
        private bool _hidden;

        /// <summary>Per-window logical row height and accessible View caption.</summary>
        private ExplorerRows _rows = ExplorerRows.Details;

        /// <summary>Retains precision wheel motion independently for each browser.</summary>
        private int _viewWheelRemainder;

        /// <summary>Show folder shortcuts when the window is wide enough.</summary>
        private bool _navigation = true;

        /// <summary>Inspector mode for this window.</summary>
        private FilePart _pane = FilePart.Details;

        /// <summary>Single-use child selection for the current navigation.</summary>
        private FolderFocus? _focus;

        /// <summary>Latest issued request.</summary>
        private long _generation;

        /// <summary>Reject activation during a query.</summary>
        private bool _pending;

        /// <summary>A pending navigation or filter takes precedence over any later sort request.</summary>
        private bool _resetSelection;

        /// <summary>Summary of an extended selection in this view only.</summary>
        private string _selectionLabel = string.Empty;

        /// <summary>Selected virtual index.</summary>
        private int _selected;

        /// <summary>Initializes a new instance of the <see cref="ExplorerWindow"/> class.</summary>
        /// <param name="host">Shell services.</param>
        /// <param name="handle">Top-level window.</param>
        internal ExplorerWindow(Desktop host, nint handle)
        {
            _host = host;
            _owner = new(handle);
            _tooltips = new(handle);
            _colors = new(host._model.Settings.Theme, (int)GetDpiForWindow(handle));
        }

        /// <summary>Gets the browser frame.</summary>
        internal nint Window => _owner.Window;

        /// <summary>Gets native hover descriptions owned by this frame.</summary>
        internal ExplorerTooltips Tooltips => _tooltips;

        /// <summary>Gets a value indicating whether the current folder has settled.</summary>
        internal bool Ready => !_pending;

        /// <summary>Gets the selected directory.</summary>
        internal string Directory => _tabs.Path;

        /// <summary>Gets a value indicating whether sync badges occupy their own column.</summary>
        private bool ShowStatusColumn => !_rows.Wide && _view.Badges is not null;

        /// <summary>Gets the currently selected entry.</summary>
        private Tile Selected => _pending || (uint)_selected >= (uint)_view.Count ? default : _view.Row(_selected, _rows != ExplorerRows.Tiles);

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!_host._explorers.Remove(Window))
            {
                return;
            }

            _view.Badges?.Retire();
            InterruptDrag();
            _locationsSubscription?.Dispose();
            _drivesSubscription?.Dispose();
            _iconsSubscription?.Dispose();
            _progressSubscription?.Dispose();
            _completionSubscription?.Dispose();
            _stop.Cancel();
            _feed?.Stop();
            if (_host._explorers.Count == 0)
            {
                _host._selectionRows = [];
            }

            _host.ReleaseUnusedFileIcons();
            _host.ForgetChildren(Window);
            _tooltips.Dispose();
            _owner.Dispose();
            _colors.Dispose();
            _stop.Dispose();
        }

        /// <summary>Creates the virtual list and starts the first read without waiting for storage.</summary>
        /// <param name="directory">Initial folder.</param>
        /// <param name="additional">Selected folders for inactive tabs.</param>
        /// <param name="focus">Initial selection and hidden item preference.</param>
        /// <exception cref="ArgumentOutOfRangeException">The additional folders exceed the tab limit.</exception>
        internal void Initialize(string directory, ReadOnlySpan<string> additional, FolderFocus? focus)
        {
            const uint InputStyle = 0x50010080;
            const uint Limit = 0xC5;
            _feed = _host.OpenFeed(Publish);
            _locationsSubscription = _host._locationChanges.Subscribe(_feed.SetLocations);
            _drivesSubscription = _host._driveChanges.Subscribe(RefreshIndex);
            _iconsSubscription = _host._iconChanges.Subscribe(RepaintIcons);
            _progressSubscription = _host._transferProgress.Subscribe(TransferChanged);
            _completionSubscription = _host._transferCompletion.Subscribe(result => TransferFinished(result.Error, result.Source, result.Renamed));
            _host.RefreshLocations();
            _edit = _host.Child(Window, EditId, string.Empty, "Edit", InputStyle);
            _address = _host.Child(Window, Address, string.Empty, "Edit", InputStyle);
            _list = _host.Child(Window, FolderList, string.Empty, "ListBox", FileListStyle);
            _ = SendMessage(_edit, Limit, InputLength, 0);
            _ = SendMessage(_address, Limit, InputLength, 0);
            _ = _host.Child(Window, ActionButton, "Open");
            _ = _host.Child(Window, Exposure, "Hidden files");
            _tooltips.Add(GetDlgItem(Window, Exposure));
            _ = _host.Child(Window, CancelTransferButton, "Cancel file operation");
            _tabs.Visit(directory);
            if (!_tabs.AddFolders(additional))
            {
                throw new ArgumentOutOfRangeException(nameof(additional));
            }

            _ = _tabs.Select(0);
            _host.SetFrame(Window);
            Resize();
            var token = _stop.Token;
            _ = Task.Run(() => _feed.RunAsync(token), token);
            _hidden = focus.GetValueOrDefault().Hidden;
            Request(true, focus: focus);
            _ = ShowWindow(Window, ShowNormal);
            _ = SetFocus(_list);
        }

        /// <summary>Republishes drive results after a device or shared index change.</summary>
        /// <param name="deviceChanged">Refresh drive names on hardware changes.</param>
        internal void RefreshIndex(bool deviceChanged = false)
        {
            if (Directory.Length == 0 && (deviceChanged || _tabs.Filter.Length != 0))
            {
                Request(false, preserve: true);
            }
        }

        /// <summary>Publishes file operation status and reconciles affected folders.</summary>
        /// <param name="error">Failure message if applicable.</param>
        /// <param name="source">Original source path.</param>
        /// <param name="renamed">Successful rename destination leaf, if any.</param>
        internal void TransferFinished(string? error, string source, string? renamed)
        {
            _view.FollowRename(source, renamed);
            _status = error ?? "Operation completed";
            TransferChanged(_host.TransferLabel);
            _generation = _feed!.SupersedeAndReload();
            Repaint();
        }

        /// <summary>Paints visible rows and the details pane.</summary>
        internal void Repaint()
        {
            _ = InvalidateRect(Window, 0, 0);
            _ = InvalidateRect(_list, 0, 0);
        }

        /// <summary>Updates the preview and list for a shared icon completion.</summary>
        /// <param name="full">Whether a miss would evict another icon.</param>
        internal void RepaintIcons(bool full)
        {
            _host.PaintIconTarget(Window, full);
            _host.PaintIconTarget(_list, full);
        }

        /// <summary>Dispatches browser messages without changing the launcher selection.</summary>
        /// <param name="message">Windows message.</param>
        /// <param name="word">First argument.</param>
        /// <param name="data">Second argument.</param>
        /// <returns>Native result.</returns>
        internal nint Handle(uint message, nuint word, nint data) =>
            (message == 0x004E && _tooltips.Describe(data)) || (_dragRow >= 0 && DragMessage(message, word, data)) ? 0 : FrameMessage(message, word, data);

        /// <summary>Applies the latest generation only, on the window thread.</summary>
        /// <param name="generation">Read generation.</param>
        /// <param name="view">Complete matching rows.</param>
        internal void Publish(long generation, FolderView view)
        {
            if (_owner.IsClosed || _generation != generation || _host._renamingFolder == view.Directory)
            {
                return;
            }

            CancelDrag();
            var previous = _view;
            var retain = view.IsRefreshOf(previous, _resetSelection);
            _resetSelection = false;
            _pending = false;
            _view.Badges?.Retire();
            _host.BindStorage(view);
            view.BindStatus(view.Places, _host.IconsReady);
            _view = view;
            UpdateDropTarget();
            if (previous.FirstDrive.HasValue != view.FirstDrive.HasValue || _places != view.Places || _layout.HasStatus != ShowStatusColumn)
            {
                _places = view.Places;
                Arrange();
            }

            if (retain)
            {
                _host.RefreshSelection(_list, previous, view);
                SyncSelection();
                Repaint();
                return;
            }

            ResetRows(view);
            Repaint();
        }

        /// <summary>Removes disconnected accounts from the focus order and restores newly connected accounts.</summary>
        /// <param name="handle">Native control.</param>
        /// <param name="part">Button identifier.</param>
        /// <param name="bounds">New client coordinates.</param>
        private static void MoveButton(nint handle, FilePart part, NativeRect bounds)
        {
            MoveControl(handle, bounds);
            if (part >= FilePart.Cloud1)
            {
                _ = ShowWindow(handle, bounds == default ? Hide : ShowWithoutActivation);
            }
        }

        /// <summary>Updates only the footer and its keyboard-accessible cancel button.</summary>
        /// <param name="label">Active transfer label, cleared when idle.</param>
        private unsafe void TransferChanged(string? label)
        {
            var cancel = GetDlgItem(Window, CancelTransferButton);
            _ = ShowWindow(cancel, label is null ? Hide : ShowWithoutActivation);
            var footer = _client with { Top = _layout.Results.Bottom };
            _ = InvalidateRect(Window, (nint)(&footer), 0);
        }

        /// <summary>Consumes an initial selection only after its matching generation arrives.</summary>
        /// <param name="view">Current rows.</param>
        private void ResetRows(FolderView view)
        {
            const uint SetCount = 0x1A7;
            _ = SendMessage(_list, SetSelection, 0, -1);
            _ = SendMessage(_list, SetCount, (nuint)view.Count, 0);
            if (_focus is { } target)
            {
                _focus = null;
                _selected = view.Locate(target);
                if (_selected < 0)
                {
                    _status = "Item unavailable in this folder view.";
                }
            }

            if (_selected >= 0)
            {
                _selected = Math.Min(_selected, Math.Max(0, view.Count - 1));
                SelectFileRow(_list, _selected);
            }

            _selectionLabel = string.Empty;
        }

        /// <summary>Replaces font and geometry resources at a monitor transition.</summary>
        /// <param name="dpi">New display scale.</param>
        /// <param name="area">Suggested frame.</param>
        private void ScaleWindow(int dpi, NativeRect area)
        {
            using var old = _colors;
            _colors = new(_host._model.Settings.Theme, dpi);
            MoveControl(Window, area);
            Resize();
        }

        /// <summary>Applies native dimensions after a window size change.</summary>
        /// <param name="force">Apply changes to style or DPI even when the size is identical.</param>
        private void Resize(bool force = true)
        {
            _ = GetClientRect(Window, out var bounds);
            if (!force && bounds == _client)
            {
                return;
            }

            _client = bounds;
            var grid = new PanelGrid(bounds.Right, bounds.Bottom, _colors, _host.Metrics);
            _layout = new(grid, _colors, _pane != FilePart.None, _navigation, _pane == FilePart.Preview);
            MoveControl(_list, _layout.Results);
            MoveControl(_edit, _layout.Input);
            MoveControl(GetDlgItem(Window, ActionButton), _layout.Action);
            MoveControl(GetDlgItem(Window, Exposure), _layout.Close);
            MoveControl(GetDlgItem(Window, CancelTransferButton), _layout.Cancel);
            TransferChanged(_host.TransferLabel);
            _ = SendMessage(_edit, SetFont, (nuint)_colors.Font, 1);
            _ = SendMessage(_address, SetFont, (nuint)_colors.Font, 1);
            SetView(_rows);
        }

        /// <summary>Reuses child controls and updates the address and tab strip.</summary>
        private void Arrange()
        {
            _layout.Update(_tabs, _order, _reverse, _places, ShowStatusColumn, _view.FirstDrive.HasValue);
            ArrangeButtons(FilePart.Back, FilePart.End);
            UpdateNavigation();
            ArrangeEntry();
            Repaint();
        }

        /// <summary>Positions the requested range of native buttons.</summary>
        /// <param name="first">First control to update.</param>
        /// <param name="end">Exclusive control bound.</param>
        private void ArrangeButtons(FilePart first, FilePart end)
        {
            for (var part = first; part < end; part++)
            {
                var cell = _layout[part];
                ref var button = ref _buttons[part - FilePart.Back];
                var bounds = cell.Bounds;
                var label = part switch
                {
                    FilePart.View => _rows.Caption,
                    FilePart.Checks => CheckCaption,
                    _ => cell.Title ?? string.Empty,
                };
                if (button.Handle == 0)
                {
                    if (bounds.Right > bounds.Left)
                    {
                        button = (_host.Child(Window, (int)part, label, bounds: bounds), bounds);
                        _tooltips.Add(button.Handle);
                    }

                    continue;
                }

                _host.Caption(button.Handle, label);
                if (button.Bounds != bounds)
                {
                    MoveButton(button.Handle, part, bounds);
                    button.Bounds = bounds;
                }

                _ = InvalidateRect(button.Handle, 0, 0);
            }
        }

        /// <summary>Updates navigation and disables sorting on the fixed drive list.</summary>
        private void UpdateNavigation()
        {
            for (var header = FilePart.Name; header <= FilePart.Size; header++)
            {
                _ = EnableWindow(GetDlgItem(Window, (int)header), _view.FirstDrive.HasValue ? 0 : 1);
            }

            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.Back), _tabs.CanBack ? 1 : 0);
            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.Forward), _tabs.CanForward ? 1 : 0);
            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.CloseTab), _tabs.Count > 1 ? 1 : 0);
            _ = SendText(_edit, 0x1501, 1, Directory.Length == 0 ? "Search all drives" : "Search this folder");
        }

        /// <summary>Swaps the path button with an edit box for explicit input.</summary>
        private void ArrangeEntry()
        {
            var address = _layout[FilePart.Address].Bounds;
            var editing = _mode.Length != 0;
            UpdateDropTarget();
            MoveControl(GetDlgItem(Window, (int)FilePart.Address), editing ? default : address);
            MoveControl(_address, editing ? address : default);
        }

        /// <summary>Dispatches normal frame messages outside pointer capture.</summary>
        /// <param name="message">Message identifier.</param>
        /// <param name="word">First argument.</param>
        /// <param name="data">Second argument.</param>
        /// <returns>Native message result.</returns>
        private unsafe nint FrameMessage(uint message, nuint word, nint data)
        {
            switch (message)
            {
                case FileContextMessage when (nint)word == _list:
                {
                    BrowserContext(data);
                    return 0;
                }

                case 0x0233:
                {
                    ReceiveDrop((nint)word);
                    return 0;
                }

                case CloseMessage:
                {
                    Dispose();
                    return 0;
                }

                case 0x0005:
                {
                    Resize(false);
                    return 0;
                }

                case 0x02E0:
                {
                    ScaleWindow((int)(word & 0xFFFF), *(NativeRect*)data);
                    return 0;
                }

                case 0x000F:
                {
                    Paint();
                    return 0;
                }

                case 0x0014:
                {
                    return 1;
                }

                case 0x002B:
                {
                    Draw(in *(DrawRequest*)data);
                    return 1;
                }

                case 0x0133 or 0x0134 or 0x0138:
                {
                    return _colors.Apply((nint)word, message == 0x0133);
                }

                case 0x0111:
                {
                    Command((int)(word & 0xFFFF), (int)(word >> 16));
                    return 0;
                }

                default:
                {
                    return CallWindowProc(_host._previous, Window, message, word, data);
                }
            }
        }

        /// <summary>Starts or replaces a cancellable folder or indexed query.</summary>
        /// <param name="reload">Whether to reread storage.</param>
        /// <param name="preserve">Keep marked folder entries across a presentation change.</param>
        /// <param name="focus">Child to select once when this request publishes.</param>
        private void Request(bool reload, bool preserve = false, FolderFocus? focus = null)
        {
            DriveCatalog? catalog = null;
            if (Directory.Length == 0 && _tabs.Filter.Length != 0)
            {
                _host.StartDrives();
                catalog = _host.Drives;
            }

            _focus = focus;
            _resetSelection |= !preserve;
            _pending = true;
            UpdateDropTarget();
            _generation = _feed!.Request(Directory, _order, _hidden, _tabs.Filter, reload, _reverse, catalog);
        }
    }
}
