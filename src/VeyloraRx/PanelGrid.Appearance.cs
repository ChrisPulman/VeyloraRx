// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Sizes the three desktop columns and the compact row of classic styles.</summary>
internal readonly partial record struct PanelGrid
{
    /// <summary>Calculates button edges from shared cumulative positions to avoid DPI rounding drift.</summary>
    /// <param name="index">Gallery position.</param>
    /// <param name="palette">Display scale.</param>
    /// <returns>The themed button bounds.</returns>
    internal NativeRect StyleButton(int index, Palette palette)
    {
        const int Gap = 10;
        const int ClassicHeight = 44;
        var gap = palette.Scale(Gap);
        var classic = index >= Appearance.Featured;
        var count = classic ? Appearance.Classic : Appearance.Columns;
        var column = classic ? index - Appearance.Featured : index % count;
        var row = index / Appearance.Columns;
        var span = Search.Right - Search.Left + gap;
        var left = Search.Left + (column * span / count);
        var right = Search.Left + ((column + 1) * span / count) - gap;
        var baseline = Detail.Bottom - palette.Scale(ClassicHeight);
        var height = baseline - Results.Top;
        return classic
            ? Box(left, baseline, right, Detail.Bottom)
            : Box(left, Results.Top + (row * height / count), right, Results.Top + ((row + 1) * height / count) - gap);
    }
}
