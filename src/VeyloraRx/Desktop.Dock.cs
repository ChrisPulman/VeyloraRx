// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Expands the dock at its display edge without a polling loop or a global pointer hook.</summary>
internal sealed partial class Desktop
{
    /// <summary>Reads a packed Windows screen point.</summary>
    /// <param name="point">Screen coordinates.</param>
    /// <returns>Nonzero when the interactive cursor is available.</returns>
    internal delegate int CursorReader(out long point);

    /// <summary>Gets the pointer location reader.</summary>
    internal CursorReader ReadCursor { get; init; } = GetCursorPos;

    /// <summary>Tests signed screen coordinates, including monitors left of the primary display.</summary>
    /// <param name="bounds">The visible dock bounds.</param>
    /// <param name="point">The packed pointer coordinates.</param>
    /// <returns>Whether the cursor lies over the dock.</returns>
    private static bool ContainsCursor(NativeRect bounds, long point)
    {
        const int WordBits = 32;
        var x = (int)point;
        var y = (int)(point >> WordBits);
        return x >= bounds.Left && x < bounds.Right && y >= bounds.Top && y < bounds.Bottom;
    }

    /// <summary>Sizes the dock entirely within its monitor so adjacent screens stay unobstructed.</summary>
    /// <param name="strip">The destination display.</param>
    /// <param name="collapse">Whether to leave only the edge target visible.</param>
    private void SizeDock(DisplayStrip strip, bool collapse)
    {
        const int EdgeHeight = 3;
        var area = strip.Lower?.Bounds ?? (_recovery.IsActive ? strip.Monitor.Bounds : strip.Monitor.WorkArea);
        if (strip.Colors.Family != Settings.ThemeFamily.VeyloraRx)
        {
            SizeThemedDock(strip, area, collapse);
            return;
        }

        var width = area.Right - area.Left;
        var height = strip.Colors.Scale(collapse ? EdgeHeight : Metrics.Strip);
        var y = _model.Settings.DockEdge == "top" ? area.Top : area.Bottom - height;
        strip.Collapsed = collapse;
        strip.DockBounds = new() { Left = area.Left, Right = area.Right, Top = y, Bottom = y + height };
        _ = SetWindowPos(strip.Footer, SurfaceTop, area.Left, y, width, height, NoActivate);
        RoundSurface(strip.Footer, width, height, 0);
        ArrangeDock(strip, width, height);
    }

    /// <summary>Expands only a collapsed footer under the pointer.</summary>
    /// <param name="window">The surface receiving a pointer move.</param>
    private void ExpandDock(nint window)
    {
        if (StripFor(window) is { Collapsed: true } strip && window == strip.Footer)
        {
            SizeDock(strip, false);
        }
    }

    /// <summary>Checks for pointer departure at the existing status tick frequency.</summary>
    private void CollapseIdleDocks()
    {
        if (!_model.Settings.DockAutoHide)
        {
            return;
        }

        foreach (var strip in _strips)
        {
            if (!strip.Collapsed && ReadCursor(out var point) != 0 && !ContainsCursor(strip.DockBounds, point))
            {
                SizeDock(strip, true);
            }
        }
    }
}
