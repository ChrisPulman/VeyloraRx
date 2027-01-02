// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Paints the independent file browser.</summary>
internal sealed partial class Palette
{
    /// <summary>Logical size of the enlarged thumbnail in the preview pane.</summary>
    internal const int ExplorerArt = 208;

    /// <summary>Width of the larger content icon.</summary>
    private const int ContentIcon = 44;

    /// <summary>Width reserved for an optional selection checkbox.</summary>
    private const int CheckWidth = 24;

    /// <summary>Gets the exclusive checkbox hit boundary in device pixels.</summary>
    internal int CheckEdge => Scale(CheckWidth);

    /// <summary>Returns the right edge of the row's icon gutter.</summary>
    /// <param name="content">Whether the view shows larger icons.</param>
    /// <returns>Exclusive boundary in client pixels.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int IconEdge(bool content) => Scale(Padding + (content ? ContentIcon : InlineIcon));

    /// <summary>Draws the Explorer frame around its native child windows.</summary>
    /// <param name="dc">Paint context.</param>
    /// <param name="client">Window client bounds.</param>
    /// <param name="layout">Current layout.</param>
    /// <param name="label">Path or error status.</param>
    /// <param name="count">Visible result count.</param>
    /// <param name="transfer">Shared status while a transfer is active.</param>
    internal void ExplorerFrame(nint dc, NativeRect client, ExplorerLayout layout, string label, int count, string? transfer = null)
    {
        const int FooterStart = 118;
        var search = layout.Search;
        var footer = layout.Results.Bottom;
        var header = layout.Detail.Top;
        Round(dc, client, Background, Line, 0);
        Round(dc, Box(0, 0, client.Right, search.Bottom + Scale(Padding)), Surface, Surface, 0);
        Round(dc, search, Surface, Line, Scale(Padding));
        Text(dc, TileText.Search, search with { Left = search.Right - Scale(TileSize) }, Symbols, Muted, Center);
        Round(dc, Box(0, header - 1, client.Right, header), Line, Line, 0);
        Round(dc, Box(layout.RailEdge - 1, header, layout.RailEdge, footer), Line, Line, 0);
        Round(dc, Box(0, footer, client.Right, client.Bottom), Surface, Line, 0);
        if (layout.HasStatus)
        {
            Text(dc, "Status", layout.Status, Small, Foreground, Center);
        }

        var baseLine = Box(Scale(Inset), footer, client.Right - Scale(Inset), client.Bottom);
        Text(dc, $"{count:N0} items", baseLine, Small, Foreground, SingleLine);
        var right = transfer is null ? baseLine.Right : layout.Cancel.Left - Scale(Padding);
        Text(dc, transfer ?? label, baseLine with { Left = Scale(FooterStart), Right = right }, Small, Muted, SingleLine | PathEllipsis);
    }

    /// <summary>Draws an accessible native command with its Fluent symbol.</summary>
    /// <param name="item">Button state and bounds.</param>
    /// <param name="cell">Current visual state.</param>
    internal void ExplorerControl(in DrawRequest item, in ExplorerCell cell)
    {
        const uint Clicked = 0x11;
        const uint Unavailable = 4;
        var part = (FilePart)item.Id;
        var rect = item.Bounds;
        var focus = (item.State & Clicked) != 0;
        var accent = cell.Active || focus;
        var background = ExplorerSurface(part);
        var dc = item.Context;
        Round(dc, rect, background, background, 0);
        if (accent || part == FilePart.Address)
        {
            Round(dc, rect, accent ? Tint : Surface, focus ? Accent : Line, Scale(Padding));
        }

        var color = accent ? Accent : Foreground;
        if ((item.State & Unavailable) != 0)
        {
            color = Line;
        }

        ExplorerLabel(dc, rect, cell, color);
    }

    /// <summary>Draws aligned metadata for one visible file.</summary>
    /// <param name="item">Native row.</param>
    /// <param name="layout">Current column coordinates.</param>
    /// <param name="row">Selected entry.</param>
    /// <param name="columns">Cached display values.</param>
    /// <param name="icon">Installed file type icon.</param>
    /// <param name="rows">Row layout and icon size.</param>
    /// <param name="display">Window checkbox and extension preferences.</param>
    internal void ExplorerRow(
        in DrawRequest item,
        ExplorerLayout layout,
        in Tile row,
        (string Date, string Kind, string Size) columns,
        Windows.ApplicationIcon? icon,
        ExplorerRows rows,
        (bool Checks, bool Extensions) display)
    {
        var checks = display.Checks;
        var titleLength = ExplorerFileName.Length(row, display.Extensions);
        var dc = item.Context;
        var rect = item.Bounds;
        var selected = (item.State & 1) != 0;
        Round(dc, rect, selected ? Tint : Background, selected ? Accent : Background, Scale(DotSize));
        var checkWidth = 0;
        if (checks)
        {
            checkWidth = CheckEdge;
            ExplorerCheck(dc, rect, selected);
        }

        if (rows.IconSize > 0)
        {
            IconCell(dc, rect, row, icon, rows.IconSize, titleLength);
            return;
        }

        var content = rows.Large;
        var size = content ? ContentIcon : InlineIcon;
        var image = rect with { Left = Scale(Padding) + checkWidth, Right = IconEdge(content) + checkWidth };
        if (!DrawApplication(dc, icon, image, size))
        {
            Text(dc, TileText.Icon(row), image, Symbols, Gold, Center);
        }

        if (rows.Wide)
        {
            WideRow(dc, rect with { Left = image.Right + Scale(Gutter) }, row, content, titleLength);
            return;
        }

        if (content)
        {
            var middle = rect.Top + ((rect.Bottom - rect.Top) >> 1);
            var path = rect with { Left = Scale(size + Inset) + checkWidth, Top = middle, Right = rect.Right - Scale(Padding), Bottom = rect.Bottom - Scale(DotSize) };
            Text(dc, row.Target, path, Small, Muted, SingleLine | PathEllipsis);
            rect = rect with { Top = rect.Top + Scale(DotSize), Bottom = middle };
        }

        void Column(FilePart part, string value, int inset, uint color, nint font, int? length = null)
        {
            var cell = layout[part].Bounds;
            var left = cell.Left - layout.Results.Left + inset;
            var right = Math.Min(rect.Right, cell.Right - layout.Results.Left) - Scale(Padding);
            _ = DrawLabel(dc, value, rect with { Left = left, Right = right }, font, color, SingleLine, length);
        }

        var status = layout.Status;
        DrawSync(dc, rect with { Left = status.Left - layout.Results.Left, Right = status.Right - layout.Results.Left }, row.Sync);
        Column(FilePart.Name, row.Title, Scale(size + Inset) + checkWidth, Foreground, content ? Strong : Small, titleLength);
        Column(FilePart.Modified, columns.Date, Scale(Gutter), Muted, Small);
        Column(FilePart.Type, columns.Kind, Scale(Gutter), Muted, Small);
        Column(FilePart.Size, columns.Size, Scale(Gutter), Muted, Small);
    }

    /// <summary>Shows a real icon and the metadata of the current file.</summary>
    /// <param name="dc">Paint context.</param>
    /// <param name="pane">Details bounds.</param>
    /// <param name="selected">Current item.</param>
    /// <param name="columns">Formatted metadata.</param>
    /// <param name="icon">Application icon.</param>
    /// <param name="preview">Display enlarged cached artwork with a compact caption.</param>
    internal void ExplorerDetail(nint dc, NativeRect pane, in Tile selected, (string Date, string Kind, string Size) columns, Windows.ApplicationIcon? icon, bool preview = false)
    {
        const int Hero = 164;
        const int Art = 72;
        const int Step = 32;
        Round(dc, pane, Background, Line, 0);
        const int CaptionAndAction = 138;
        var bottom = preview ? pane.Bottom - Scale(CaptionAndAction) : pane.Top + Scale(Hero);
        var section = pane with { Left = pane.Left + Scale(Inset), Right = pane.Right - Scale(Inset), Bottom = Math.Max(pane.Top, bottom) };
        if (!DrawApplication(dc, icon, section, preview ? ExplorerArt : Art))
        {
            Text(dc, selected.Remote ? "\uE753" : TileText.Icon(selected), section, Feature, Gold, Center);
        }

        void LineText(string value, nint font, uint color)
        {
            section = section with { Top = section.Bottom, Bottom = section.Bottom + Scale(Step) };
            Text(dc, value, section, font, color, SingleLine | PathEllipsis);
        }

        LineText(selected.Title ?? "Select an item", Strong, Foreground);
        if (selected.Title is null)
        {
            return;
        }

        if (preview)
        {
            LineText(columns.Kind, Small, Muted);
            return;
        }

        LineText(selected.Target, Small, Muted);
        LineText("Details", Strong, Foreground);
        LineText(columns.Kind, Font, Muted);
        if (selected.Sync != SyncMark.None)
        {
            LineText(SyncState.Describe(selected.Sync).Label, Small, SyncColor(selected.Sync));
        }

        LineText(columns.Date, Small, Muted);
        LineText(columns.Size, Small, Muted);
    }

    /// <summary>Paints the status icon separately from the application-provided icon.</summary>
    /// <param name="dc">Destination context.</param>
    /// <param name="bounds">Status column.</param>
    /// <param name="mark">Provider state.</param>
    internal void DrawSync(nint dc, NativeRect bounds, SyncMark mark)
    {
        if (mark != SyncMark.None)
        {
            Text(dc, SyncState.Describe(mark).Glyph, bounds, Symbols, SyncColor(mark), Center);
        }
    }

    /// <summary>Returns the state colour for the selected theme.</summary>
    /// <param name="mark">Provider state.</param>
    /// <returns>Windows colour.</returns>
    internal uint SyncColor(SyncMark mark) => mark switch
    {
        SyncMark.Failed => SyncError,
        SyncMark.Paused or SyncMark.Warning => Gold,
        SyncMark.Local or SyncMark.Pinned => SyncGreen,
        _ => SyncBlue,
    };

    /// <summary>Matches the navigation strip and keeps the sidebar on the content background.</summary>
    /// <param name="part">Native button identifier.</param>
    /// <returns>Windows background colour.</returns>
    private uint ExplorerSurface(FilePart part) => part is <= FilePart.Address or >= FilePart.NewTab and <= FilePart.Tab8 ? Surface : Background;

    /// <summary>Draws a command name and glyph.</summary>
    /// <param name="dc">Native drawing context.</param>
    /// <param name="rect">Control rectangle.</param>
    /// <param name="cell">Command.</param>
    /// <param name="color">Icon color.</param>
    private void ExplorerLabel(nint dc, NativeRect rect, in ExplorerCell cell, uint color)
    {
        var image = cell.IconOnly ? rect : rect with { Right = Scale(Corner + InlineIcon) };
        Text(dc, cell.Icon, image, Symbols, cell.Icon == "\uE753" ? SyncBlue : color, Center);
        if (cell.IconOnly)
        {
            return;
        }

        var left = cell.Icon.Length == 0 ? Gutter : TileSize;
        Text(dc, cell.Title, rect with { Left = Scale(left), Right = rect.Right - Scale(Padding) }, Small, Foreground, SingleLine | PathEllipsis);
    }

    /// <summary>Uses the available row width for filenames with a trailing provider badge.</summary>
    /// <param name="dc">Native paint context.</param>
    /// <param name="rect">Text and status area after the icon.</param>
    /// <param name="row">Visible entry.</param>
    /// <param name="tile">Include the cached metadata subtitle.</param>
    /// <param name="titleLength">Number of visible title characters.</param>
    private void WideRow(nint dc, NativeRect rect, in Tile row, bool tile, int titleLength)
    {
        rect.Right = DrawResultSync(dc, rect, row.Sync) - Scale(Padding);
        if (!tile)
        {
            _ = DrawLabel(dc, row.Title, rect, Font, Foreground, SingleLine, titleLength);
            return;
        }

        var middle = rect.Top + ((rect.Bottom - rect.Top) / Half);
        _ = DrawLabel(dc, row.Title, rect with { Top = rect.Top + Scale(Gutter), Bottom = middle }, Strong, Foreground, SingleLine, titleLength);
        Text(dc, row.Metadata ?? row.Target, rect with { Top = middle, Bottom = rect.Bottom - Scale(Gutter) }, Small, Muted, SingleLine | PathEllipsis);
    }

    /// <summary>Paints the selection state inside the same gutter used for hit testing.</summary>
    /// <param name="dc">Paint context.</param>
    /// <param name="row">Native row bounds.</param>
    /// <param name="selected">Whether Windows currently selects the row.</param>
    private void ExplorerCheck(nint dc, NativeRect row, bool selected)
    {
        var size = Scale(Inset);
        var left = row.Left + Scale(DotSize);
        var top = row.Top + ((row.Bottom - row.Top - size) / Half);
        var box = Box(left, top, left + size, top + size);
        Round(dc, box, selected ? Accent : Surface, selected ? Accent : Muted, Scale(DotSize));
        if (selected)
        {
            Text(dc, "\uE73E", box, Symbols, Background, Center);
        }
    }

    /// <summary>Draws artwork above a centred filename and optional sync badge.</summary>
    /// <param name="dc">Native drawing surface.</param>
    /// <param name="rect">Current column cell.</param>
    /// <param name="row">Visible file.</param>
    /// <param name="icon">Cached application icon or thumbnail.</param>
    /// <param name="size">Requested logical size.</param>
    /// <param name="length">Visible filename length.</param>
    private void IconCell(nint dc, NativeRect rect, in Tile row, Windows.ApplicationIcon? icon, int size, int length)
    {
        const int LabelHeight = 28;
        var split = rect.Bottom - Scale(LabelHeight);
        var image = rect with { Top = rect.Top + Scale(DotSize), Bottom = split };
        if (!DrawApplication(dc, icon, image, size))
        {
            Text(dc, TileText.Icon(row), image, Symbols, Gold, Center);
        }

        var label = rect with { Top = split, Left = rect.Left + Scale(Gutter), Right = rect.Right - Scale(Gutter) };
        label.Right = DrawResultSync(dc, label, row.Sync);
        _ = DrawLabel(dc, row.Title, label, Small, Foreground, Center, length);
    }
}
