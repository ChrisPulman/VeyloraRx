// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Hosts modeless file browser windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Manages one modeless browser on the desktop thread.</summary>
    internal sealed partial class ExplorerWindow : IDisposable
    {
        /// <summary>Editable location or file name.</summary>
        private const int Address = 204;

        /// <summary>Hidden file switch.</summary>
        private const int Exposure = 205;

        /// <summary>Normal row height.</summary>
        private const int DetailHeight = 38;

        /// <summary>Compact row height.</summary>
        private const int CompactHeight = 30;

        /// <summary>Shared services.</summary>
        private readonly Desktop _host;

        /// <summary>Window lifetime.</summary>
        private readonly CancellationTokenSource _stop = new();

        /// <summary>Independent navigation history.</summary>
        private readonly ExplorerTabs _tabs = new();

        /// <summary>Native frame.</summary>
        private readonly OwnedWindow _owner;

        /// <summary>Materialized buttons and their last placements.</summary>
        private readonly (nint Handle, NativeRect Bounds)[] _buttons = new (nint Handle, NativeRect Bounds)[FilePart.End - FilePart.Back];

        /// <summary>Shared local sync locations.</summary>
        private Tile[] _places = [];

        /// <summary>Last physical client size.</summary>
        private NativeRect _client;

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

        /// <summary>Current filter.</summary>
        private string _filter = string.Empty;

        /// <summary>Active entry action.</summary>
        private string _mode = string.Empty;

        /// <summary>Footer text.</summary>
        private string _status = string.Empty;

        /// <summary>Captured rename target.</summary>
        private string _renameSource = string.Empty;

        /// <summary>Sort column.</summary>
        private FolderOrder _order;

        /// <summary>Reverse the field default.</summary>
        private bool _reverse;

        /// <summary>Include hidden files.</summary>
        private bool _hidden;

        /// <summary>Compact rows.</summary>
        private bool _compact;

        /// <summary>Show selected metadata.</summary>
        private bool _details = true;

        /// <summary>Latest issued request.</summary>
        private long _generation;

        /// <summary>Reject activation during a query.</summary>
        private bool _pending;

        /// <summary>Selected virtual index.</summary>
        private int _selected;

        /// <summary>Initializes a new instance of the <see cref="ExplorerWindow"/> class.</summary>
        /// <param name="host">Shell services.</param>
        /// <param name="handle">Top-level window.</param>
        internal ExplorerWindow(Desktop host, nint handle)
        {
            _host = host;
            _owner = new(handle);
            _colors = new(host._model.Settings.Theme, (int)GetDpiForWindow(handle));
        }

        /// <summary>Gets the browser frame.</summary>
        internal nint Window => _owner.Window;

        /// <summary>Gets a value indicating whether the current folder has settled.</summary>
        internal bool Ready => !_pending;

        /// <summary>Gets the selected directory.</summary>
        internal string Directory => _tabs.Path;

        /// <summary>Gets the current non-stale selection.</summary>
        private Tile Selected => _pending || _selected >= _view.Count ? default : _view.Row(_selected, true);

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!_host._explorers.Remove(Window))
            {
                return;
            }

            _view.Badges?.Retire();
            _stop.Cancel();
            _feed?.Stop();
            _host.ForgetChildren(Window);
            _owner.Dispose();
            _colors.Dispose();
            _stop.Dispose();
        }

        /// <summary>Creates the virtual list and starts the first read without waiting for storage.</summary>
        /// <param name="directory">Initial folder.</param>
        internal void Initialize(string directory)
        {
            const uint InputStyle = 0x50010080;
            const uint VirtualStyle = 0x50212111;
            const uint Limit = 0xC5;
            _feed = _host.CreateFeed((generation, view) => _host.Enqueue(() => Publish(generation, view)));
            _host.RefreshLocations();
            _edit = _host.Child(Window, EditId, string.Empty, "Edit", InputStyle);
            _address = _host.Child(Window, Address, string.Empty, "Edit", InputStyle);
            _list = _host.Child(Window, FolderList, string.Empty, "ListBox", VirtualStyle);
            _ = SendMessage(_edit, Limit, InputLength, 0);
            _ = SendMessage(_address, Limit, InputLength, 0);
            _ = _host.Child(Window, ActionButton, "Open");
            _ = _host.Child(Window, Exposure, "Hidden files");
            _tabs.Visit(directory);
            _host.SetFrame(Window);
            Resize();
            var token = _stop.Token;
            _ = Task.Run(() => _feed.RunAsync(token), token);
            Request(true);
            _ = ShowWindow(Window, ShowNormal);
            _ = SetFocus(_list);
        }

        /// <summary>Queues a shared sync root update without changing the selected tab.</summary>
        /// <param name="locations">Account discovery for this refresh.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void SetLocations(Lazy<Tile[]> locations) => _feed!.SetLocations(locations);

        /// <summary>Republishes drive results after a device or shared index change.</summary>
        /// <param name="deviceChanged">Refresh drive names on hardware changes.</param>
        internal void RefreshIndex(bool deviceChanged = false)
        {
            if (Directory.Length == 0 && (deviceChanged || _filter.Length != 0))
            {
                Request(false);
            }
        }

        /// <summary>Publishes file operation status and reconciles affected folders.</summary>
        /// <param name="error">Failure message if applicable.</param>
        internal void TransferFinished(string? error)
        {
            _status = error ?? "Operation completed";
            _feed!.Invalidate();
            Repaint();
        }

        /// <summary>Paints visible rows and the details pane.</summary>
        internal void Repaint()
        {
            _ = InvalidateRect(Window, 0, 0);
            _ = InvalidateRect(_list, 0, 0);
        }

        /// <summary>Dispatches browser messages without changing the launcher selection.</summary>
        /// <param name="message">Windows message.</param>
        /// <param name="word">First argument.</param>
        /// <param name="data">Second argument.</param>
        /// <returns>Native result.</returns>
        internal unsafe nint Handle(uint message, nuint word, nint data)
        {
            switch (message)
            {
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

        /// <summary>Applies the latest generation only, on the window thread.</summary>
        /// <param name="generation">Read generation.</param>
        /// <param name="view">Complete matching rows.</param>
        internal void Publish(long generation, FolderView view)
        {
            if (_owner.IsClosed || _generation != generation)
            {
                return;
            }

            const uint SetCount = 0x1A7;
            _pending = false;
            _view.Badges?.Retire();
            view.BindStatus(view.Places, _host.IconsReady);
            _view = view;
            if (_places != view.Places || _layout.HasStatus != (view.Badges is not null))
            {
                _places = view.Places;
                Arrange();
            }

            _selected = Math.Clamp(_selected, 0, Math.Max(0, view.Count - 1));
            _ = SendMessage(_list, SetCount, (nuint)view.Count, 0);
            _ = SendMessage(_list, SelectListItem, (nuint)_selected, 0);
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
            _layout = new(grid, _colors, _details);
            MoveControl(_list, _layout.Results);
            MoveControl(_edit, _layout.Input);
            MoveControl(GetDlgItem(Window, ActionButton), _layout.Action);
            MoveControl(GetDlgItem(Window, Exposure), _layout.Close);
            _ = SendMessage(_edit, SetFont, (nuint)_colors.Font, 1);
            _ = SendMessage(_address, SetFont, (nuint)_colors.Font, 1);
            _ = SendMessage(_list, ItemHeight, 0, _colors.Scale(_compact ? CompactHeight : DetailHeight));
            Arrange();
        }

        /// <summary>Reuses child controls and updates the address and tab strip.</summary>
        private void Arrange()
        {
            _layout.Update(_tabs, _order, _reverse, _places, _view.Badges is not null);
            for (var part = FilePart.Back; part < FilePart.End; part++)
            {
                var cell = _layout[part];
                ref var button = ref _buttons[part - FilePart.Back];
                var bounds = cell.Bounds;
                if (button.Handle == 0)
                {
                    if (bounds.Right > bounds.Left)
                    {
                        button = (_host.Child(Window, (int)part, cell.Title, bounds: bounds), bounds);
                    }

                    continue;
                }

                _host.Caption(button.Handle, cell.Title ?? string.Empty);
                if (button.Bounds != bounds)
                {
                    MoveButton(button.Handle, part, bounds);
                    button.Bounds = bounds;
                }

                _ = InvalidateRect(button.Handle, 0, 0);
            }

            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.Back), _tabs.CanBack ? 1 : 0);
            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.Forward), _tabs.CanForward ? 1 : 0);
            _ = EnableWindow(GetDlgItem(Window, (int)FilePart.CloseTab), _tabs.Count > 1 ? 1 : 0);
            _ = SendText(_edit, 0x1501, 1, Directory.Length == 0 ? "Search all drives" : "Search this folder");
            ArrangeEntry();
            Repaint();
        }

        /// <summary>Swaps the path button with an edit box for explicit input.</summary>
        private void ArrangeEntry()
        {
            var address = _layout[FilePart.Address].Bounds;
            var editing = _mode.Length != 0;
            MoveControl(GetDlgItem(Window, (int)FilePart.Address), editing ? default : address);
            MoveControl(_address, editing ? address : default);
        }

        /// <summary>Starts or replaces a cancellable folder or indexed query.</summary>
        /// <param name="reload">Whether to reread storage.</param>
        private void Request(bool reload)
        {
            DriveCatalog? catalog = null;
            if (Directory.Length == 0 && _filter.Length != 0)
            {
                _host.StartDrives();
                catalog = _host.Drives;
            }

            _pending = true;
            _generation = _feed!.Request(Directory, _order, _hidden, _filter, reload, _reverse, catalog);
        }
    }
}
