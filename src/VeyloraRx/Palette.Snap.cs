// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Draws a selected zone using the same boundaries as the placement service.</summary>
internal sealed partial class Palette
{
    /// <summary>Renders the work area and the active placement on a row or preview.</summary>
    /// <param name="dc">Paint destination.</param>
    /// <param name="bounds">Outer diagram.</param>
    /// <param name="zone">Selected work-area region.</param>
    /// <param name="icon">Application image when available.</param>
    /// <param name="compact">Whether this is the miniature in a list row.</param>
    private void ZoneMap(nint dc, NativeRect bounds, SnapZone zone, ApplicationIcon? icon, bool compact)
    {
        const int AppSize = 28;
        const int MiniInset = 3;
        const int MiniVertical = 6;
        var radius = Scale(compact ? MiniInset : Padding);
        var side = Scale(compact ? MiniInset : 0);
        var vertical = Scale(compact ? MiniVertical : 0);
        var screen = Box(bounds.Left + side, bounds.Top + vertical, bounds.Right - side, bounds.Bottom - vertical);
        Round(dc, screen, Background, Line, radius);
        var margin = Scale(compact ? Half : MiniVertical);
        var area = new LayoutRectangle(screen.Left + margin, screen.Top + margin, screen.Right - margin, screen.Bottom - margin);
        Round(dc, Box(area.Left, area.Top, area.Right, area.Bottom), Tint, Tint, radius);
        _ = WindowLayoutGeometry.TrySnap(zone, in area, out var rectangle);
        var active = Box(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
        Round(dc, active, Accent, Accent, radius);
        if (!compact)
        {
            _ = DrawApplication(dc, icon, active, AppSize);
        }
    }
}
