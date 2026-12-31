// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Partitions integer perimeters without gaps or accumulated rounding.</summary>
internal static class WindowLayoutGeometry
{
    /// <summary>Defines half and quarter subdivisions.</summary>
    private const int Halves = 2;

    /// <summary>Defines third subdivisions.</summary>
    private const int Thirds = 3;

    /// <summary>Calculates one snap perimeter for placement or a UI preview.</summary>
    /// <param name="zone">The requested snap zone.</param>
    /// <param name="area">The target monitor work area.</param>
    /// <param name="rectangle">The requested screen perimeter.</param>
    /// <returns>Whether the zone has a positive perimeter within the work area.</returns>
    internal static bool TrySnap(SnapZone zone, in LayoutRectangle area, out LayoutRectangle rectangle)
    {
        rectangle = default;
        if (area.Right <= area.Left || area.Bottom <= area.Top || !Enum.IsDefined(zone))
        {
            return false;
        }

        var middleX = Boundary(area.Left, area.Right, 1, Halves);
        var middleY = Boundary(area.Top, area.Bottom, 1, Halves);
        var firstThird = Boundary(area.Left, area.Right, 1, Thirds);
        var secondThird = Boundary(area.Left, area.Right, Thirds - 1, Thirds);
        rectangle = zone switch
        {
            SnapZone.Left => area with { Right = middleX },
            SnapZone.Right => area with { Left = middleX },
            SnapZone.TopLeft => new(area.Left, area.Top, middleX, middleY),
            SnapZone.TopRight => new(middleX, area.Top, area.Right, middleY),
            SnapZone.BottomLeft => new(area.Left, middleY, middleX, area.Bottom),
            SnapZone.BottomRight => new(middleX, middleY, area.Right, area.Bottom),
            SnapZone.LeftThird => area with { Right = firstThird },
            SnapZone.CenterThird => area with { Left = firstThird, Right = secondThird },
            SnapZone.RightThird => area with { Left = secondThird },
            _ => area,
        };
        return rectangle.Right > rectangle.Left && rectangle.Bottom > rectangle.Top;
    }

    /// <summary>Builds a balanced partition for each captured task.</summary>
    /// <param name="kind">The requested arrangement.</param>
    /// <param name="area">The available screen perimeter.</param>
    /// <param name="count">The task count.</param>
    /// <returns>The requested task perimeters.</returns>
    internal static LayoutRectangle[] Create(WindowLayoutKind kind, in LayoutRectangle area, int count)
    {
        if (count <= 0 || area.Right <= area.Left || area.Bottom <= area.Top || !Enum.IsDefined(kind))
        {
            return [];
        }

        var columns = kind switch
        {
            WindowLayoutKind.Columns => count,
            WindowLayoutKind.Rows => 1,
            _ => (int)Math.Ceiling(Math.Sqrt(count)),
        };
        var rows = (int)((count + (long)columns - 1) / columns);
        var rectangles = new LayoutRectangle[count];
        var index = 0;
        for (var row = 0; row < rows; row++)
        {
            var rowColumns = (count / rows) + (row < count % rows ? 1 : 0);
            var top = Boundary(area.Top, area.Bottom, row, rows);
            var bottom = Boundary(area.Top, area.Bottom, row + 1, rows);
            for (var column = 0; column < rowColumns; column++)
            {
                rectangles[index] = new(Boundary(area.Left, area.Right, column, rowColumns), top, Boundary(area.Left, area.Right, column + 1, rowColumns), bottom);
                index++;
            }
        }

        return rectangles;
    }

    /// <summary>Rounds a shared perimeter from its original origin.</summary>
    /// <param name="start">The original near edge.</param>
    /// <param name="end">The original far edge.</param>
    /// <param name="index">The partition boundary.</param>
    /// <param name="divisions">The partition count.</param>
    /// <returns>The exact shared integer boundary.</returns>
    private static int Boundary(int start, int end, int index, int divisions) => (int)(start + ((((long)end - start) * index) / divisions));
}
