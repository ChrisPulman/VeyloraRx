// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Draws fixed-size sparklines at the current monitor scale.</summary>
internal sealed partial class Palette
{
    /// <summary>Right-aligns partial history and uses the same vertical scale for every sample.</summary>
    /// <param name="dc">The target device context.</param>
    /// <param name="bounds">The available plot area.</param>
    /// <param name="samples">Oldest to newest, encoded as Unicode block heights.</param>
    private void Plot(nint dc, NativeRect bounds, ReadOnlySpan<char> samples)
    {
        const int Slots = 30;
        const int Levels = 8;
        const int GapRatio = 3;
        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var gap = Math.Max(1, width / (Slots * GapRatio));
        var edge = bounds.Right;
        for (var i = samples.Length - 1; i >= 0; i--)
        {
            var left = bounds.Right - ((samples.Length - i) * width / Slots);
            var top = bounds.Bottom - (height * (samples[i] - '▁' + 1) / Levels);
            var bar = Box(left + gap, top, edge, bounds.Bottom);
            var color = i == samples.Length - 1 ? Iris : Accent;
            Round(dc, bar, color, color, gap);
            edge = left;
        }
    }
}
