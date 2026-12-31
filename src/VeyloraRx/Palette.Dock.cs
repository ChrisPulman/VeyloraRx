// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        const int MarkerSpace = 10;
        const int AngularRadius = 3;
        const int SoftRadius = 8;
        const int BadgeHeight = 18;
        var dc = item.Context;
        var bounds = item.Bounds;
        _ = FillRect(dc, in bounds, Brush);
        var inset = Scale(TileInset);
        var tile = Box(bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset);
        if (selected)
        {
            Round(dc, tile, Tint, Tint, Scale(Family == ThemeFamily.Plasma ? AngularRadius : SoftRadius));
        }

        var image = bounds with { Bottom = bounds.Bottom - Scale(MarkerSpace) };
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
