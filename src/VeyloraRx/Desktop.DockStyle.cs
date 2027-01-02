// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Arranges compact icon docks while retaining native accessible button captions.</summary>
internal sealed partial class Desktop
{
    /// <summary>Resolves a task only for a reusable native task button.</summary>
    /// <param name="strip">The containing display, when present.</param>
    /// <param name="id">Native control identifier.</param>
    /// <returns>The projected application or an empty command entry.</returns>
    private static DockEntry DockTask(DisplayStrip? strip, uint id)
    {
        var slot = (int)id - FirstTask;
        return slot is >= 0 and < DisplayStrip.Capacity && strip is not null ? strip.Tasks[slot] : default;
    }

    /// <summary>Reserves toolbar space without displacing the last task on narrow monitors.</summary>
    /// <param name="colors">Monitor palette and scale.</param>
    /// <param name="width">Granted panel width.</param>
    /// <returns>Search, controls and clock widths.</returns>
    private static (int Search, int Control, int Clock) PanelTools(Palette colors, int width)
    {
        const int Threshold = 720;
        const int SearchBox = 220;
        const int LabelWidth = 112;
        const int Launcher = 48;
        const int Quick = 46;
        const int Clock = 90;
        if (width < colors.Scale(Threshold) || colors.Family == Settings.ThemeFamily.Mac)
        {
            return default;
        }

        var search = colors.Family == Settings.ThemeFamily.Windows ? colors.WindowsSearch switch
        {
            "Label" => colors.Scale(LabelWidth),
            "Icon" => colors.Scale(Launcher),
            "Hidden" => 0,
            _ => colors.Scale(SearchBox),
        } : colors.Scale(Launcher);
        return (search, colors.Scale(Quick), colors.Scale(Clock));
    }

    /// <summary>Places secondary controls within the existing appbar grant.</summary>
    /// <param name="dock">Panel handle.</param>
    /// <param name="start">Task group start.</param>
    /// <param name="end">Tray end.</param>
    /// <param name="top">Vertical offset.</param>
    /// <param name="height">Height of one button.</param>
    /// <param name="tools">Allocated widths, zero for a compact dock.</param>
    private static void ArrangePanelTools(nint dock, int start, int end, int top, int height, (int Search, int Control, int Clock) tools)
    {
        MoveControl(GetDlgItem(dock, (int)ShellPage.Search), new() { Left = start, Top = top, Right = start + tools.Search, Bottom = top + height });
        Place(GetDlgItem(dock, (int)ShellPage.Controls), end - tools.Clock - tools.Control, top, tools.Control, height);
        Place(GetDlgItem(dock, (int)ShellPage.Calendar), end - tools.Clock, top, tools.Clock, height);
    }

    /// <summary>Places four utility shortcuts around the visible application tiles.</summary>
    /// <param name="strip">The display dock.</param>
    /// <param name="width">Dock width in pixels.</param>
    /// <param name="height">Dock height in pixels.</param>
    private static void ArrangeThemedDock(DisplayStrip strip, int width, int height)
    {
        var colors = strip.Colors;
        var style = DockStyle.For(colors.Family);
        var padding = Math.Min(colors.Scale(style.Padding), width / (DockStyle.Commands * Two));
        var count = Math.Min(strip.Slots, DockStyle.Populated(strip.Tasks));
        var tiles = count + DockStyle.Commands;
        var top = strip.Collapsed ? height : 0;
        var dock = strip.Footer;
        var (search, control, clock) = PanelTools(colors, width);
        var available = width - (padding * Two) - search - control - clock;
        var span = Math.Min(available, colors.Scale(style.Tile) * tiles);
        var centered = colors.Family == Settings.ThemeFamily.Windows && !colors.LeftAligned;
        var start = centered ? padding + Math.Min((available - span + control + clock) / Two, available - span) : padding;
        ArrangePanelTools(dock, start + (span / tiles), width - padding, top, height, (search, control, clock));
        padding = start + search;
        ReadOnlySpan<int> commands = [(int)ShellPage.Windows, DesktopsButton, (int)ShellPage.Pins, (int)ShellPage.Shelf];
        for (var index = 0; index < commands.Length; index++)
        {
            var position = index < Two ? index : count + index;
            var left = padding + (span * position / tiles);
            var tile = padding + (span * (position + 1) / tiles) - left;
            Place(GetDlgItem(dock, commands[index]), index == 0 ? start : left, top, tile, height);
        }

        for (var index = 0; index < count; index++)
        {
            var position = index + Two;
            var left = padding + (span * position / tiles);
            Place(strip.Buttons[index], left, top, padding + (span * (position + 1) / tiles) - left, height);
        }

        // Moving overlapping child windows can preserve pixels copied from their old neighbours.
        // Repaint the final layout, including every child, after all positions have settled.
        RedrawSurface(dock);
    }

    /// <summary>Repaints a complete surface and its child controls after their layout settles.</summary>
    /// <param name="window">Surface whose retained client pixels are stale.</param>
    private static void RedrawSurface(nint window)
    {
        const uint RepaintChildren = 0x0085;
        _ = RedrawWindow(window, 0, 0, RepaintChildren);
    }

    /// <summary>Selects themed icon painting for footers and ordinary label painting elsewhere.</summary>
    /// <param name="parent">Containing surface.</param>
    /// <param name="item">Native owner-draw request.</param>
    /// <param name="selected">Native focus or pressed state.</param>
    private void PaintCommand(nint parent, in DrawRequest item, bool selected)
    {
        var strip = StripFor(parent);
        var colors = strip?.Colors ?? _palette;
        var label = _captions.GetValueOrDefault(item.Window, string.Empty);
        var entry = DockTask(strip, item.Id);
        var themed = strip?.Footer == parent && colors.Family != Settings.ThemeFamily.VeyloraRx;
        var size = themed ? DockStyle.For(colors.Family).Icon : SmallPixels;
        var icon = TargetIcon(entry.Task, entry.Pin, colors.Scale(size));
        var active = selected || entry.Task?.IsActive == true;
        if (themed)
        {
            colors.DockButton(in item, label, active, entry.Task is not null, icon);
            return;
        }

        colors.Button(in item, label, active, icon);
    }

    /// <summary>Reflows compact docks only when the visible application count changes.</summary>
    /// <param name="strip">The updated display dock.</param>
    /// <param name="previous">Previously populated task count.</param>
    private void ResizeDockPopulation(DisplayStrip strip, int previous)
    {
        if (strip.Colors.Family == Settings.ThemeFamily.VeyloraRx || previous == DockStyle.Populated(strip.Tasks))
        {
            return;
        }

        SizeDock(strip, strip.Collapsed);
    }

    /// <summary>Positions a compact dock inside its usable monitor rectangle.</summary>
    /// <param name="strip">The display dock.</param>
    /// <param name="area">Available monitor bounds.</param>
    /// <param name="collapse">Whether only the edge target is visible.</param>
    private void SizeThemedDock(DisplayStrip strip, Layout.DisplayBounds area, bool collapse)
    {
        const int EdgeHeight = 3;
        var colors = strip.Colors;
        var style = DockStyle.For(colors.Family);
        var edge = Math.Min(colors.Scale(style.Inset), (area.Right - area.Left - 1) / Two);
        var available = Math.Max(1, area.Right - area.Left - (edge * Two));
        var (search, control, clock) = PanelTools(colors, available);
        strip.Slots = DockStyle.Capacity(available - search - control - clock, colors.Scale(style.Tile), colors.Scale(style.Padding));
        var count = Math.Min(strip.Slots, DockStyle.Populated(strip.Tasks));
        var width = colors.Family == Settings.ThemeFamily.Mac
            ? Math.Min(available, colors.Scale(((count + DockStyle.Commands) * style.Tile) + (style.Padding * Two)))
            : available;
        var left = area.Left + ((area.Right - area.Left - width) / Two);
        var height = colors.Scale(collapse ? EdgeHeight : Math.Max(Metrics.Strip, style.Height));
        var inset = collapse ? 0 : edge;
        var y = _model.Settings.DockEdge == "top" ? area.Top + inset : area.Bottom - height - inset;
        strip.Collapsed = collapse;
        strip.DockBounds = new() { Left = left, Right = left + width, Top = y, Bottom = y + height };
        _ = SetWindowPos(strip.Footer, SurfaceTop, left, y, width, height, NoActivate);
        RoundSurface(strip.Footer, width, height, collapse ? 0 : colors.Scale(style.Radius));
        ArrangeThemedDock(strip, width, height);
    }
}
