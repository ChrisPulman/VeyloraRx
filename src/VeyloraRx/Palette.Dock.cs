// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Draws native application images and family-specific running indicators.</summary>
internal sealed partial class Palette
{
    /// <summary>Paints an icon tile while its native button keeps the full accessible label.</summary>
    /// <param name="item">The native owner-draw request.</param>
    /// <param name="label">Accessible caption used for an overflow badge.</param>
    /// <param name="selected">Whether the button is pressed, focused or active.</param>
    /// <param name="running">Whether the tile represents a running application.</param>
    /// <param name="applicationIcon">The borrowed native application image.</param>
    internal void DockButton(in DrawRequest item, string label, bool selected, bool running, Windows.ApplicationIcon? applicationIcon)
    {
        const int TileInset = 4;
        const int BadgeHeight = 18;
        var dc = item.Context;
        var bounds = item.Bounds;
        _ = FillRect(dc, in bounds, Brush);
        var inset = Scale(TileInset);
        var tile = Box(bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset);
        if (item.Id == (uint)ShellPage.Calendar)
        {
            Text(dc, label, bounds, Small, Foreground, Center);
            return;
        }

        if (item.Id == (uint)ShellPage.Search)
        {
            DockSearch(dc, tile, selected);
            return;
        }

        if (selected)
        {
            SelectedTile(dc, tile);
        }

        var image = DockImage(bounds);
        var style = DockStyle.For(Family);
        if (!DrawApplication(dc, applicationIcon, image, style.Icon))
        {
            var glyph = ButtonIcon(item.Id) ?? "\uE8A5";
            Text(dc, glyph, image, Feature, selected ? Accent : Foreground, Center);
        }

        if (running)
        {
            DockIndicator(dc, bounds, selected);
        }

        if (label.StartsWith("More  +", StringComparison.Ordinal))
        {
            Text(dc, label, bounds with { Top = bounds.Bottom - Scale(BadgeHeight) }, Small, Accent, Center);
        }
    }

    /// <summary>Paints the active tile background.</summary>
    /// <param name="dc">Device context.</param>
    /// <param name="tile">Tile bounds.</param>
    private void SelectedTile(nint dc, NativeRect tile)
    {
        const int AngularRadius = 3;
        const int SoftRadius = 8;
        if (Family == ThemeFamily.Mac)
        {
            GlassRim(dc, tile, Tint, Scale(SoftRadius));
            return;
        }

        Round(dc, tile, Tint, Tint, Scale(Family == ThemeFamily.Plasma ? AngularRadius : SoftRadius));
    }

    /// <summary>Reserves the Mac running indicator gutter.</summary>
    /// <param name="bounds">Button bounds.</param>
    /// <returns>Art bounds.</returns>
    private NativeRect DockImage(NativeRect bounds)
    {
        const int MarkerSpace = 10;
        return Family == ThemeFamily.Mac ? bounds with { Bottom = bounds.Bottom - Scale(MarkerSpace) } : bounds;
    }

    /// <summary>Draws the Fluent search capsule or the compact Plasma launcher.</summary>
    /// <param name="dc">Paint target.</param>
    /// <param name="tile">Button content area.</param>
    /// <param name="selected">Pressed or focused state.</param>
    private void DockSearch(nint dc, NativeRect tile, bool selected)
    {
        if (Family == ThemeFamily.Windows && WindowsSearch != "Icon")
        {
            var box = tile with { Top = tile.Top + Scale(DotSize), Bottom = tile.Bottom - Scale(DotSize) };
            Round(dc, box, Surface, selected ? Accent : Line, Scale(PillCorner));
            Text(dc, TileText.Search, box with { Right = box.Left + Scale(TileSize) }, Symbols, Foreground, Center);
            Text(dc, "Search", box with { Left = box.Left + Scale(TileSize) }, Font, Foreground, SingleLine);
            return;
        }

        Text(dc, TileText.Search, tile, Symbols, Accent, Center);
    }

    /// <summary>Paints dots on Mac, a top highlight on Plasma and a bottom bar on Windows.</summary>
    /// <param name="dc">The native drawing context.</param>
    /// <param name="bounds">The task tile bounds.</param>
    /// <param name="selected">Whether this application is active.</param>
    private void DockIndicator(nint dc, NativeRect bounds, bool selected)
    {
        const int Dot = 4;
        const int ActiveWidth = 18;
        const int IdleWidth = 7;
        const int Thickness = 3;
        const int EdgeInset = 3;
        var mac = Family == ThemeFamily.Mac;
        var width = Scale(selected ? ActiveWidth : IdleWidth);
        if (mac)
        {
            width = Scale(Dot);
        }

        var height = Scale(mac ? Dot : Thickness);
        var center = (bounds.Left + bounds.Right) / Half;
        var top = Family == ThemeFamily.Plasma ? bounds.Top + Scale(EdgeInset) : bounds.Bottom - Scale(EdgeInset) - height;
        var marker = Box(center - (width / Half), top, center + ((width + 1) / Half), top + height);
        var color = selected ? Accent : Muted;
        Round(dc, marker, color, color, height);
    }
}
