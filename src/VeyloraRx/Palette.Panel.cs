// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Renders launcher chrome, the preview and the keyboard guide into a single frame.</summary>
internal sealed partial class Palette
{
    /// <summary>Compatible drawing surface allocated lazily for the launcher.</summary>
    private PanelFrame? _frame;

    /// <summary>Groups actions under a short category label.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The resulting category title value.</returns>
    internal static string CategoryTitle(in Tile row) => row.Verb switch
    {
        "window" => "WINDOW",
        ShellModel.SnapVerb => "SNAP WINDOW",
        ShellModel.ArrangeVerb => "WINDOW LAYOUT",
        "workspace" => "VIRTUAL DESKTOP",
        "launch" => "APP OR FILE",
        "file" => "FILE",
        "browse" => "FOLDER",
        "task" or "plan" => "PLANS",
        "control" or "reveal" or ShellModel.NativeVerb => "WINDOWS",
        "copy" => "CLIPBOARD",
        _ => "VEYLORARX",
    };

    /// <summary>Composes the launcher into a compatible bitmap.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="grid">The grid.</param>
    /// <param name="page">The page.</param>
    /// <param name="row">The row.</param>
    /// <param name="count">The count.</param>
    /// <param name="display">The display.</param>
    /// <param name="applicationIcon">The borrowed preview image for this paint.</param>
    internal void Panel(nint dc, in PanelGrid grid, ShellPage page, in Tile row, int count, string display, Windows.ApplicationIcon? applicationIcon = null)
    {
        const uint SourceCopy = 0x00CC0020;
        if (_frame is null || _frame.Width != grid.Width || _frame.Height != grid.Height)
        {
            _frame?.Dispose();
            _frame = new(dc, grid.Width, grid.Height);
        }

        if (_frame.Context == 0)
        {
            Content(dc, in grid, page, row, count, display, applicationIcon);
            return;
        }

        Content(_frame.Context, in grid, page, row, count, display, applicationIcon);
        _ = BitBlt(dc, 0, 0, grid.Width, grid.Height, _frame.Context, 0, 0, SourceCopy);
    }

    /// <summary>Shares the artwork height between native thumbnails and the icon fallback.</summary>
    /// <param name="card">Preview card in physical pixels.</param>
    /// <returns>The available height.</returns>
    internal int IllustrationHeight(NativeRect card)
    {
        const int Illustration = 126;
        const int Third = 3;
        return Math.Min(Scale(Illustration), (card.Bottom - card.Top) / Third);
    }

    /// <summary>Names each panel in the title bar.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The resulting page title value.</returns>
    private static string PageTitle(ShellPage page) => page switch
    {
        ShellPage.Search => "Launcher",
        ShellPage.Snap => "Snap window",
        ShellPage.Access => "Windows access",
        ShellPage.Pins => "Pinned apps",
        ShellPage.Controls => "Control centre",
        ShellPage.Shelf => "File shelf",
        ShellPage.Clipboard => "Clipboard history",
        ShellPage.Power => "Power and system",
        _ => page.ToString(),
    };

    /// <summary>Paints the static panel frame and current selection.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="grid">The grid.</param>
    /// <param name="page">The page.</param>
    /// <param name="row">The row.</param>
    /// <param name="count">The count.</param>
    /// <param name="display">The display.</param>
    /// <param name="applicationIcon">The borrowed preview image for this paint.</param>
    private void Content(nint dc, in PanelGrid grid, ShellPage page, in Tile row, int count, string display, Windows.ApplicationIcon? applicationIcon)
    {
        const int BrandWidth = 115;
        const int SearchIconEnd = 42;
        const int FooterHeight = 44;
        var full = Box(0, 0, grid.Width, grid.Height);
        _ = FillRect(dc, in full, Brush);
        var left = grid.Search.Left;
        var caption = Box(left, grid.Close.Top, grid.Explorer.Left > 0 ? grid.Explorer.Left : grid.Desktops.Left, grid.Close.Bottom);
        Wordmark(dc, caption, HeadingSize, Heading, Foreground, BrandLetters);
        caption.Left += Scale(BrandWidth);
        Text(dc, PageTitle(page), caption, Font, Muted, SingleLine);
        SearchField(dc, grid.Search);
        var lens = grid.Search with { Right = left + Scale(SearchIconEnd) };
        Text(dc, TileText.Search, lens, Symbols, Accent, Center);
        var title = Box(grid.Results.Left + Scale(Padding), grid.Search.Bottom, grid.Results.Right, grid.Results.Top);
        Text(dc, count == 0 ? "NO MATCHES" : "RESULTS", title, Small, Muted, SingleLine);
        if (count > grid.PageRows)
        {
            title.Right = grid.PreviousPage.Left - Scale(Padding);
        }

        Text(dc, count.ToString(System.Globalization.CultureInfo.InvariantCulture), title, Small, Muted, Right);
        if (grid.Detail.Right > 0)
        {
            Preview(dc, grid.Detail, row, applicationIcon);
        }

        Footer(dc, Box(left, grid.Height - Scale(FooterHeight), grid.Search.Right, grid.Height), display);
    }

    /// <summary>Paints the details of the highlighted result.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="card">The card.</param>
    /// <param name="row">The row.</param>
    /// <param name="applicationIcon">The borrowed preview image for this paint.</param>
    private void Preview(nint dc, NativeRect card, in Tile row, Windows.ApplicationIcon? applicationIcon)
    {
        const int TitleHeight = 60;
        const int AboveAction = 76;
        const int LabelSize = 30;
        const uint Wrapped = 0x10 | 0x800 | 1;
        const uint WrappedTitle = Wrapped | 0x2000 | 0x8000; // DT_EDITCONTROL | DT_END_ELLIPSIS
        Round(dc, card, Surface, Line, PreviewRadius);
        var center = (card.Left + card.Right) / Half;
        var art = IllustrationHeight(card);
        if (!row.HasPreview)
        {
            Artwork(dc, center, card.Top + (art / Half), row, applicationIcon);
        }

        var label = Box(card.Left, card.Top + art, card.Right, card.Top + art + Scale(LabelSize));
        Text(dc, CategoryTitle(row), label, Small, Accent, Center);
        var titleTop = label.Bottom + Scale(Padding);
        var title = Box(card.Left + Scale(Gutter), titleTop, card.Right - Scale(Gutter), titleTop + Scale(TitleHeight));
        var height = DrawLabel(dc, row.Title ?? "No results", title, row.Chart.IsEmpty ? Heading : Strong, Foreground, WrappedTitle);
        var hintBottom = card.Bottom - Scale(AboveAction);
        var hintTop = Math.Min(hintBottom, titleTop + height + Scale(Inset));
        var hint = Box(card.Left + Scale(InlineIcon), hintTop, card.Right - Scale(InlineIcon), hintBottom);
        var description = TileText.Hint(row);
        if (Path.IsPathFullyQualified(description))
        {
            Text(dc, description, hint with { Bottom = Math.Min(hintBottom, hint.Top + Scale(LabelSize)) }, Small, Muted, Center | PathEllipsis);
            return;
        }

        Text(dc, description, hint, Font, Muted, Wrapped);
    }

    /// <summary>Places the selected action glyph over a dotted grid.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="row">The row.</param>
    /// <param name="applicationIcon">The borrowed preview image for this paint.</param>
    private void Artwork(nint dc, int x, int y, in Tile row, Windows.ApplicationIcon? applicationIcon)
    {
        const int Extent = 6;
        const int Vertical = 2;
        const int Radius = 33;
        const int Trail = 9;
        var step = Scale(Inset);
        var dot = Scale(Half);
        for (var i = -Extent; i <= Extent; i++)
        {
            for (var j = -Vertical; j <= Vertical; j++)
            {
                var left = x + (step * i);
                var top = y + (step * j);
                Round(dc, Box(left, top, left + dot, top + dot), Line, Line, dot);
            }
        }

        if (!row.Chart.IsEmpty)
        {
            const int HalfWidth = 103;
            const int HalfHeight = 34;
            Plot(dc, Box(x - Scale(HalfWidth), y - Scale(HalfHeight), x + Scale(HalfWidth), y + Scale(HalfHeight)), row.Chart.Span);
            return;
        }

        if (row.Verb == ShellModel.SnapVerb)
        {
            const int ScreenWidth = 160;
            const int ScreenHeight = 88;
            var span = Scale(ScreenWidth) / Half;
            var height = Scale(ScreenHeight) / Half;
            ZoneMap(dc, Box(x - span, y - height, x + span, y + height), row.Zone, applicationIcon, false);
            return;
        }

        if (row.Verb == ShellModel.ArrangeVerb && row.Target != "Undo")
        {
            LayoutArt(dc, x, y, row.Target);
            return;
        }

        var radius = Scale(Radius);
        var offset = Scale(Trail);
        var corner = Family == ThemeFamily.Plasma ? ControlRadius : Scale(Inset);
        var tile = Box(x - radius, y - radius, x + radius, y + radius);
        if (Family == ThemeFamily.Mac)
        {
            Round(dc, Box(tile.Left - offset, tile.Top - offset, tile.Right + offset, tile.Bottom + offset), Tint, Line, radius + offset);
        }
        else
        {
            Round(dc, Box(tile.Left - offset, tile.Top + offset, tile.Right - offset, tile.Bottom + offset), Tint, Line, corner);
        }

        Round(dc, tile, Background, Line, corner);
        const int PreviewSize = 48;
        if (!DrawApplication(dc, applicationIcon, tile, PreviewSize))
        {
            Text(dc, TileText.Icon(row), tile, Feature, Category(row), Center);
        }
    }

    /// <summary>Previews shared layout boundaries in a miniature desktop.</summary>
    /// <param name="dc">Memory device context.</param>
    /// <param name="x">Horizontal center.</param>
    /// <param name="y">Vertical center.</param>
    /// <param name="kind">Selected arrangement.</param>
    private void LayoutArt(nint dc, int x, int y, string kind)
    {
        const int HalfWidth = 74;
        const int HalfHeight = 43;
        const int BuildingBlocks = 3;
        const int TabHeight = 5;
        var width = Scale(HalfWidth);
        var height = Scale(HalfHeight);
        var gap = Scale(DotSize);
        var box = Box(x - width, y - height, x + width, y + height);
        Round(dc, box, Background, Line, Scale(Corner));
        var (columns, rows) = kind switch
        {
            "Columns" => (BuildingBlocks, 1),
            "Rows" => (1, BuildingBlocks),
            _ => (Half, Half),
        };
        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < columns; col++)
            {
                var left = box.Left + gap + (((width * Half) - gap) * col / columns);
                var right = box.Left + (((width * Half) - gap) * (col + 1) / columns);
                var top = box.Top + gap + (((height * Half) - gap) * row / rows);
                var bottom = box.Top + (((height * Half) - gap) * (row + 1) / rows);
                var accent = (row + col) % Half == 0 ? Accent : Iris;
                Round(dc, Box(left, top, right, bottom), Tint, accent, gap);
                Round(dc, Box(left + gap, top + gap, left + ((right - left) / Half), top + gap + Scale(TabHeight)), accent, accent, gap);
            }
        }
    }

    /// <summary>Aligns shortcuts and the current monitor label.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="rect">The rect.</param>
    /// <param name="display">The display.</param>
    private void Footer(nint dc, NativeRect rect, string display)
    {
        const int Shortcuts = 330;
        const int Narrow = 510;
        var line = rect with { Bottom = rect.Top + 1 };
        Round(dc, line, Line, Line, 0);
        Text(dc, "↑ ↓   Navigate       Enter   Select       Esc   Back", rect, Small, Muted, SingleLine);
        if (rect.Right <= Scale(Narrow))
        {
            return;
        }

        rect.Left += Scale(Shortcuts);
        Text(dc, display, rect, Small, Muted, Right);
    }
}
