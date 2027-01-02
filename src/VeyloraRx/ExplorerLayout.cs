// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;
using VeyloraRx.Shelf;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Computes responsive file browser coordinates once per arrangement in device pixels.</summary>
[System.Diagnostics.DebuggerDisplay("Results = {Results}")]
internal sealed class ExplorerLayout
{
    /// <summary>Tab gap in logical pixels.</summary>
    private const int TabGap = 3;

    /// <summary>Close top in logical pixels.</summary>
    private const int CloseTop = 4;

    /// <summary>Button top in logical pixels.</summary>
    private const int ButtonTop = 5;

    /// <summary>Tab top in logical pixels.</summary>
    private const int TabTop = 6;

    /// <summary>Close margin in logical pixels.</summary>
    private const int CloseMargin = 9;

    /// <summary>Address gap in logical pixels.</summary>
    private const int AddressGap = 10;

    /// <summary>Field inset in logical pixels.</summary>
    private const int FieldInset = 14;

    /// <summary>Action bottom in logical pixels.</summary>
    private const int ActionBottom = 16;

    /// <summary>Action gap in logical pixels.</summary>
    private const int ActionGap = 22;

    /// <summary>Input gap in logical pixels.</summary>
    private const int InputGap = 34;

    /// <summary>Close bottom in logical pixels.</summary>
    private const int CloseBottom = 39;

    /// <summary>Button bottom in logical pixels.</summary>
    private const int ButtonBottom = 40;

    /// <summary>Tab bottom in logical pixels.</summary>
    private const int TabBottom = 41;

    /// <summary>Name percent in logical pixels.</summary>
    private const int NamePercent = 43;

    /// <summary>Field top in logical pixels.</summary>
    private const int FieldTop = 49;

    /// <summary>Forward left in logical pixels.</summary>
    private const int ForwardLeft = 52;

    /// <summary>Close inset in logical pixels.</summary>
    private const int CloseInset = 53;

    /// <summary>Action top in logical pixels.</summary>
    private const int ActionTop = 56;

    /// <summary>Input top in logical pixels.</summary>
    private const int InputTop = 57;

    /// <summary>Date percent in logical pixels.</summary>
    private const int DatePercent = 69;

    /// <summary>Cut width in logical pixels.</summary>
    private const int CutWidth = 74;

    /// <summary>Input bottom in logical pixels.</summary>
    private const int InputBottom = 80;

    /// <summary>Copy width in logical pixels.</summary>
    private const int CopyWidth = 84;

    /// <summary>Field bottom in logical pixels.</summary>
    private const int FieldBottom = 85;

    /// <summary>Type percent in logical pixels.</summary>
    private const int TypePercent = 86;

    /// <summary>View width in logical pixels.</summary>
    private const int ViewWidth = 88;

    /// <summary>Up left in logical pixels.</summary>
    private const int UpLeft = 92;

    /// <summary>Window width in logical pixels.</summary>
    private const int WindowWidth = 120;

    /// <summary>Details width in logical pixels.</summary>
    private const int DetailsWidth = 106;

    /// <summary>Rename width in logical pixels.</summary>
    private const int RenameWidth = 108;

    /// <summary>New width in logical pixels.</summary>
    private const int NewWidth = 122;

    /// <summary>Refresh left in logical pixels.</summary>
    private const int RefreshLeft = 132;

    /// <summary>Handoff width in logical pixels.</summary>
    private const int HandoffWidth = 172;

    /// <summary>Address left in logical pixels.</summary>
    private const int AddressLeft = 176;

    /// <summary>Max search in logical pixels.</summary>
    private const int MaxSearch = 320;

    /// <summary>Drive overview label.</summary>
    private const string ComputerLabel = "This PC";

    /// <summary>Width needed for the places list.</summary>
    private const int WithPlaces = 740;

    /// <summary>Search width divisor.</summary>
    private const int Three = 3;

    /// <summary>Width needed for a third pane.</summary>
    private const int WithDetails = 1010;

    /// <summary>Logical sidebar width.</summary>
    private const int Rail = 204;

    /// <summary>Width reserved for file information.</summary>
    private const int Inspector = 266;

    /// <summary>Column header origin.</summary>
    private const int Header = 140;

    /// <summary>Top of virtual rows.</summary>
    private const int Rows = 180;

    /// <summary>Logical bottom strip.</summary>
    private const int Footer = 36;

    /// <summary>Height of a navigation target.</summary>
    private const int Step = 38;

    /// <summary>Left and right margins.</summary>
    private const int Gap = 12;

    /// <summary>Shared placement buffer.</summary>
    private readonly ExplorerCell[] _cells = new ExplorerCell[FilePart.End - FilePart.Back];

    /// <summary>Current scaling provider.</summary>
    private readonly Palette _palette;

    /// <summary>Width for the current display.</summary>
    private readonly int _width;

    /// <summary>Initializes a new instance of the <see cref="ExplorerLayout"/> class.</summary>
    /// <param name="grid">Window size.</param>
    /// <param name="palette">Scale provider.</param>
    /// <param name="details">Show the inspector when space allows.</param>
    /// <param name="navigation">Show places when space allows.</param>
    /// <param name="preview">Reserve the inspector for preview instead of details.</param>
    internal ExplorerLayout(in PanelGrid grid, Palette palette, bool details, bool navigation = true, bool preview = false)
    {
        _palette = palette;
        _width = grid.Width;
        var split = navigation && _width >= Px(WithPlaces) ? Px(Rail) : 0;
        var right = details && _width >= Px(WithDetails) ? _width - Px(Inspector) : _width;
        const int CancelWidth = 104;
        const int Margin = 4;
        var bottom = grid.Height - Px(Footer);
        Cancel = Box(_width - Px(CancelWidth), bottom + Px(Margin), _width - Px(Gap), grid.Height - Px(Margin));
        Results = Box(split + Px(Gap), Px(Rows), right - Px(Gap), bottom);
        Detail = Box(right, Px(Header), _width, bottom);
        RailEdge = split;
        var searchWidth = Math.Min(Px(MaxSearch), _width / Three);
        Search = Box(_width - searchWidth, Px(FieldTop), _width - Px(Gap), Px(FieldBottom));
        Input = Box(Search.Left + Px(FieldInset), Px(InputTop), Search.Right - Px(InputGap), Px(InputBottom));
        Close = Box(_width - Px(CloseInset), Px(CloseTop), _width - Px(CloseMargin), Px(CloseBottom));
        Action = HasDetails ? Box(right + Px(ActionGap), bottom - Px(ActionTop), _width - Px(ActionGap), bottom - Px(ActionBottom)) : default;
        Toolbar(preview);
    }

    /// <summary>Gets the footer command bounds.</summary>
    internal NativeRect Cancel { get; }

    /// <summary>Gets the virtual list.</summary>
    internal NativeRect Results { get; }

    /// <summary>Gets the inspector bounds.</summary>
    internal NativeRect Detail { get; }

    /// <summary>Gets the primary action.</summary>
    internal NativeRect Action { get; }

    /// <summary>Gets the search field.</summary>
    internal NativeRect Search { get; }

    /// <summary>Gets the editable portion.</summary>
    internal NativeRect Input { get; }

    /// <summary>Gets the close button.</summary>
    internal NativeRect Close { get; }

    /// <summary>Gets the right edge of the places list.</summary>
    internal int RailEdge { get; }

    /// <summary>Gets a value indicating whether the details pane fits.</summary>
    internal bool HasDetails => Detail.Right > Detail.Left;

    /// <summary>Gets a value indicating whether sync metadata is available.</summary>
    internal bool HasStatus { get; private set; }

    /// <summary>Gets the status column header.</summary>
    internal NativeRect Status { get; private set; }

    /// <summary>Gets a button placement.</summary>
    /// <param name="part">Control to locate.</param>
    /// <returns>The current placement.</returns>
    internal ExplorerCell this[FilePart part] => _cells[part - FilePart.Back];

    /// <summary>Gets a short tab caption.</summary>
    /// <param name="path">Directory or drive view.</param>
    /// <returns>Display name.</returns>
    internal static string Caption(string path)
    {
        if (path.Length == 0)
        {
            return ComputerLabel;
        }

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return name.Length == 0 ? path : name;
    }

    /// <summary>Resolves a sidebar destination.</summary>
    /// <param name="part">Navigation key.</param>
    /// <returns>Known folder or the drive overview.</returns>
    internal static string Location(FilePart part) => part switch
    {
        FilePart.Home => Known(Environment.SpecialFolder.UserProfile),
        FilePart.Desktop => Known(Environment.SpecialFolder.DesktopDirectory),
        FilePart.Documents => Known(Environment.SpecialFolder.MyDocuments),
        FilePart.Downloads => SearchIndexOptions.DownloadsPath,
        FilePart.Pictures => Known(Environment.SpecialFolder.MyPictures),
        FilePart.Music => Known(Environment.SpecialFolder.MyMusic),
        FilePart.Videos => Known(Environment.SpecialFolder.MyVideos),
        _ => string.Empty,
    };

    /// <summary>Resolves visible tab and sidebar targets without opening folders or switching tabs.</summary>
    /// <param name="point">Packed signed client coordinates.</param>
    /// <param name="tabs">The open histories used by this layout.</param>
    /// <param name="places">Current sync roots in display order.</param>
    /// <returns>A folder path, empty for a non-folder control, or null for the list and background.</returns>
    internal string? DropLocation(long point, ExplorerTabs tabs, ReadOnlySpan<Tile> places)
    {
        const int CoordinateBits = 32;
        var x = (int)point;
        var y = (int)(point >> CoordinateBits);
        for (var part = FilePart.Home; part < FilePart.End; part++)
        {
            var bounds = this[part].Bounds;
            if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
            {
                continue;
            }

            return part switch
            {
                >= FilePart.Tab1 and <= FilePart.Tab8 => tabs[part - FilePart.Tab1],
                >= FilePart.Cloud1 => places[part - FilePart.Cloud1].Target,
                _ => Location(part),
            };
        }

        return null;
    }

    /// <summary>Updates text and state for the selected tab.</summary>
    /// <param name="tabs">Folder history.</param>
    /// <param name="order">Current column.</param>
    /// <param name="reverse">Reverse the default order.</param>
    /// <param name="places">Personal and work sync roots.</param>
    /// <param name="status">Include cloud status in the details columns.</param>
    /// <param name="drives">Show read-only volume headings on This PC.</param>
    internal void Update(ExplorerTabs tabs, FolderOrder order, bool reverse, ReadOnlySpan<Tile> places, bool status, bool drives = false)
    {
        HasStatus = status;
        Navigation(tabs);
        if (RailEdge > 0)
        {
            Locations(tabs.Path, places);
        }

        Columns(order, reverse, drives);
    }

    /// <summary>Reflows only the tabs and their adjacent buttons.</summary>
    /// <param name="tabs">Open histories in display order.</param>
    internal void UpdateTabs(ExplorerTabs tabs)
    {
        const int MaxTab = 222;
        const int TabSpace = 156;
        var left = Px(Gap);
        var width = Math.Min(Px(MaxTab), (_width - Px(TabSpace)) / tabs.Count);
        for (var index = 0; index < tabs.Count; index++)
        {
            _cells[FilePart.Tab1 - FilePart.Back + index] = new(tabs.Caption(index), "\uE8B7", Box(left, Px(TabTop), left + width - Px(TabGap), Px(TabBottom)), index == tabs.Selected);
            left += width;
        }

        Array.Clear(_cells, FilePart.Tab1 - FilePart.Back + tabs.Count, ExplorerTabs.TabLimit - tabs.Count);
        _cells[FilePart.NewTab - FilePart.Back] = new("New tab", "\uE710", Box(left, Px(ButtonTop), left + Px(Step), Px(ButtonBottom)), false, true);
        _cells[FilePart.CloseTab - FilePart.Back] = new("Close tab", "\uE8BB", Box(left + Px(Step), Px(ButtonTop), left + Px(Step + Step), Px(ButtonBottom)), false, true);
    }

    /// <summary>Gets a redirected folder without checking the network or disk.</summary>
    /// <param name="id">Special folder.</param>
    /// <returns>Configured path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Known(Environment.SpecialFolder id) => Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>Scales a logical coordinate.</summary>
    /// <param name="value">Logical distance.</param>
    /// <returns>Device pixels.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Px(int value) => _palette.Scale(value);

    /// <summary>Places the command strip.</summary>
    /// <param name="preview">Whether Preview owns the inspector.</param>
    private void Toolbar(bool preview)
    {
        const int Top = 94;
        const int Bottom = 130;
        const int PropertiesWidth = 120;
        const int TabWidth = 94;
        const int OpenWidth = 110;
        const int TextWidth = 136;
        const int CheckWidth = 148;
        const int FullToolbar = ViewWidth + TextWidth + PropertiesWidth + NewWidth + NewWidth + CutWidth + CopyWidth + CopyWidth + RenameWidth + ViewWidth + ViewWidth
            + TabWidth + OpenWidth + WindowWidth + HandoffWidth + PropertiesWidth + DetailsWidth + CheckWidth + (Gap * 3);
        const int CompactToolbar = FullToolbar - CutWidth - CopyWidth - CopyWidth - RenameWidth - ViewWidth - PropertiesWidth - CheckWidth + (Step * 7);
        var compact = _width < Px(FullToolbar);
        var dense = _width < Px(CompactToolbar);
        const int Commands = FilePart.Properties - FilePart.New + 1;
        var x = Px(Gap);
        var symbolWidth = Math.Clamp((_width - x - x) / Commands, 0, Px(Step));
        void Tool(FilePart key, string name, string icon, int width)
        {
            var symbol = dense || (compact && key is >= FilePart.Cut and <= FilePart.Invert or FilePart.Checks);
            var end = x + (symbol ? symbolWidth : Px(width));
            _cells[key - FilePart.Back] = new(name, icon, Box(x, Px(Top), end, Px(Bottom)), false, symbol);
            x = end;
        }

        Tool(FilePart.New, "New folder", "\uE8F4", NewWidth);
        Tool(FilePart.NewText, "New text file", "\uE8A5", TextWidth);
        Tool(FilePart.Zip, "ZIP", "\uF012", ViewWidth);
        Tool(FilePart.OpenWith, "Open with…", "\uE8E5", NewWidth);
        Tool(FilePart.Cut, "Cut", "\uE8C6", CutWidth);
        Tool(FilePart.Copy, "Copy", "\uE8C8", CopyWidth);
        Tool(FilePart.CopyPath, "Copy as path", "\uE71B", PropertiesWidth);
        Tool(FilePart.Paste, "Paste", "\uE77F", CopyWidth);
        Tool(FilePart.Rename, "Rename", "\uE8AC", RenameWidth);
        Tool(FilePart.Invert, "Invert", "\uE8AB", ViewWidth);
        Tool(FilePart.View, "View", "\uE8FD", ViewWidth);
        Tool(FilePart.Checks, "Item check boxes", "\uE73A", CheckWidth);
        Tool(FilePart.FolderTabs, "Tabs", "\uE710", TabWidth);
        Tool(FilePart.FolderWindow, "Window", "\uE78B", OpenWidth);
        Tool(FilePart.Actions, "Duplicate", "\uE8A7", WindowWidth);
        Tool(FilePart.Properties, "Properties", "\uE946", PropertiesWidth);
        Tool(FilePart.Windows, "Windows Explorer", "\uE8B7", HandoffWidth);
        var size = dense ? symbolWidth : Px(DetailsWidth);
        _cells[FilePart.Details - FilePart.Back] = new("Details", "\uE8A4", Box(_width - size - Px(Gap), Px(Top), _width - Px(Gap), Px(Bottom)), HasDetails && !preview, dense);
    }

    /// <summary>Places history, address and tab controls.</summary>
    /// <param name="tabs">Active history.</param>
    private void Navigation(ExplorerTabs tabs)
    {
        UpdateTabs(tabs);
        Array.Clear(_cells, FilePart.Network - FilePart.Back, FilePart.End - FilePart.Network);
        var address = tabs.Path.Length == 0 ? ComputerLabel : tabs.Path;
        _cells[FilePart.Address - FilePart.Back] = new(address, "\uE8B7", Box(Px(AddressLeft), Search.Top, Search.Left - Px(AddressGap), Search.Bottom));
        Arrow(FilePart.Back, "Back", "\uE72B", Gap);
        Arrow(FilePart.Forward, "Forward", "\uE72A", ForwardLeft);
        Arrow(FilePart.Up, "Up", "\uE74A", UpLeft);
        Arrow(FilePart.Refresh, "Refresh", "\uE72C", RefreshLeft);
    }

    /// <summary>Places one navigation button.</summary>
    /// <param name="part">Action.</param>
    /// <param name="name">Accessible name.</param>
    /// <param name="icon">Glyph.</param>
    /// <param name="left">Logical left.</param>
    private void Arrow(FilePart part, string name, string icon, int left) =>
        _cells[part - FilePart.Back] = new(name, icon, Box(Px(left), Search.Top, Px(left + Step), Search.Bottom), false, true);

    /// <summary>Places shortcuts in the sidebar.</summary>
    /// <param name="path">Active location.</param>
    /// <param name="places">Available local sync locations.</param>
    private void Locations(string path, ReadOnlySpan<Tile> places)
    {
        const int FixedRows = 11;
        const int MinimumStep = 24;
        var slots = _cells.AsSpan(FilePart.Cloud1 - FilePart.Back);
        var count = Math.Min(places.Length, slots.Length);
        var gap = Px(Gap);
        var y = Px(Header) + gap;
        var step = Math.Clamp((Results.Bottom - y - gap) / (FixedRows + count), Px(MinimumStep), Px(Step));
        void Place(FilePart part, string name, string icon, bool selected = false)
        {
            var bounds = Box(gap, y, RailEdge - gap, y + step);
            _cells[part - FilePart.Back] = new(name, icon, bounds, selected);
            y += step;
        }

        Place(FilePart.Home, "Home", "\uE80F");
        Place(FilePart.Computer, ComputerLabel, "\uE770", path.Length == 0);
        Place(FilePart.Drives, "Search all drives", "\uE721");
        Place(FilePart.Network, "Network", WindowsShortcuts.Icon(Desktop.NetworkAction));
        Place(FilePart.RecycleBin, "Recycle Bin", WindowsShortcuts.Icon(Desktop.RecycleBinAction));
        slots[count..].Clear();
        for (var i = 0; i < count; i++)
        {
            var place = places[i];
            Place(FilePart.Cloud1 + i, place.Title, "\uE753", string.Equals(path, place.Target, StringComparison.OrdinalIgnoreCase));
        }

        y += gap;
        Place(FilePart.Desktop, nameof(FilePart.Desktop), "\uE7F4");
        Place(FilePart.Downloads, "Downloads", "\uE896");
        Place(FilePart.Documents, "Documents", "\uE8A5");
        Place(FilePart.Pictures, "Pictures", "\uE91B");
        Place(FilePart.Music, "Music", "\uE8D6");
        Place(FilePart.Videos, "Videos", "\uE714");
    }

    /// <summary>Positions the column headings and current direction.</summary>
    /// <param name="order">Sort field.</param>
    /// <param name="reverse">Swap direction within each group.</param>
    /// <param name="drives">Whether the current projection lists volumes.</param>
    private void Columns(FolderOrder order, bool reverse, bool drives)
    {
        const int Percent = 100;
        var width = Results.Right - Results.Left;
        var x = Results.Left;
        void HeaderCell(FilePart part, FolderOrder field, string label, int edge)
        {
            var end = Results.Left + ((width * edge) / Percent);
            var arrow = reverse ^ (field is FolderOrder.Size or FolderOrder.Modified) ? "\uE70D" : "\uE70E";
            _cells[part - FilePart.Back] = new(label, !drives && order == field ? arrow : string.Empty, Box(x, Px(Header), end, Px(Rows)));
            x = end;
        }

        if (drives)
        {
            const int LocationEnd = 32;
            const int FreeEnd = 51;
            const int TotalEnd = 70;
            Status = default;
            HeaderCell(FilePart.Name, FolderOrder.Name, "Location", LocationEnd);
            HeaderCell(FilePart.Modified, FolderOrder.Modified, "Free space", FreeEnd);
            HeaderCell(FilePart.Type, FolderOrder.Type, "Capacity", TotalEnd);
            HeaderCell(FilePart.Size, FolderOrder.Size, "Recycle Bin", Percent);
            return;
        }

        const int CloudNamePercent = 33;
        HeaderCell(FilePart.Name, FolderOrder.Name, "Name", HasStatus ? CloudNamePercent : NamePercent);
        var dateLeft = Results.Left + ((width * NamePercent) / Percent);
        Status = Box(x, Px(Header), dateLeft, Px(Rows));
        x = dateLeft;
        HeaderCell(FilePart.Modified, FolderOrder.Modified, "Date modified", DatePercent);
        HeaderCell(FilePart.Type, FolderOrder.Type, "Type", TypePercent);
        HeaderCell(FilePart.Size, FolderOrder.Size, "Size", Percent);
    }
}
