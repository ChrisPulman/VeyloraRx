// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Supported single-task work-area placements.</summary>
public enum SnapZone
{
    /// <summary>Left half.</summary>
    Left = 0,
    /// <summary>Right half.</summary>
    Right = 1,
    /// <summary>Top left quarter.</summary>
    TopLeft = 2,
    /// <summary>Top right quarter.</summary>
    TopRight = 3,
    /// <summary>Bottom left quarter.</summary>
    BottomLeft = 4,
    /// <summary>Bottom right quarter.</summary>
    BottomRight = 5,
    /// <summary>Left third.</summary>
    LeftThird = 6,
    /// <summary>Center third.</summary>
    CenterThird = 7,
    /// <summary>Right third.</summary>
    RightThird = 8,
    /// <summary>Entire work area.</summary>
    Fill = 9,
}
