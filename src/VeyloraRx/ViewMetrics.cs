// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;

namespace VeyloraRx;

/// <summary>Logical dimensions shared by positioning and paint. Device edges round only once.</summary>
/// <param name="Strip">Bar and dock height.</param>
/// <param name="Row">Search result height.</param>
/// <param name="Width">Preferred panel width.</param>
/// <param name="Height">Preferred panel height.</param>
/// <param name="Slot">Minimum task width.</param>
[System.Diagnostics.DebuggerDisplay("{Width} × {Height}")]
internal readonly record struct ViewMetrics(int Strip, int Row, int Width, int Height, int Slot)
{
    /// <summary>Dense sizes for small screens.</summary>
    private static readonly ViewMetrics Compact = new(36, 36, 724, 510, 124);

    /// <summary>Sizes for larger touch and pointer targets.</summary>
    private static readonly ViewMetrics Spacious = new(56, 54, 978, 706, 196);

    /// <summary>Standard desktop sizes.</summary>
    private static readonly ViewMetrics Balanced = new(46, 44, 856, 592, 156);

    /// <summary>Chooses an immutable size profile.</summary>
    /// <param name="name">Validated preference.</param>
    /// <returns>Dimensions in logical pixels.</returns>
    internal static ViewMetrics Resolve(string name) => name switch
    {
        "Compact" => Compact,
        "Spacious" => Spacious,
        _ => Balanced,
    };

    /// <summary>Rounds a shared edge to the closest native pixel.</summary>
    /// <param name="value">Logical size.</param>
    /// <param name="dpi">Effective display resolution.</param>
    /// <returns>Physical size.</returns>
    internal static int Scale(int value, int dpi)
    {
        const int BaseDpi = 96;
        const int Half = 48;
        return ((value * dpi) + Half) / BaseDpi;
    }

    /// <summary>Centers a popup inside the usable monitor rectangle, including signed origins.</summary>
    /// <param name="area">Available device pixels.</param>
    /// <param name="dpi">Effective display resolution.</param>
    /// <returns>Physical bounds.</returns>
    internal DisplayBounds Popup(DisplayBounds area, int dpi)
    {
        const int Gutter = 12;
        const int Twice = 2;
        var availableWidth = area.Right - area.Left;
        var availableHeight = area.Bottom - area.Top;
        var width = Math.Clamp(Scale(Width, dpi), 1, Math.Max(1, availableWidth - Scale(Gutter * Twice, dpi)));
        var height = Math.Clamp(Scale(Height, dpi), 1, Math.Max(1, availableHeight - Scale(Strip * Twice, dpi)));
        var x = area.Left + ((availableWidth - width) / Twice);
        var y = area.Top + ((availableHeight - height) / Twice);
        return new(x, y, x + width, y + height);
    }
}
