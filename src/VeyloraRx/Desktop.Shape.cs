// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Shapes popup edges without intercepting input outside visible corners.</summary>
internal sealed partial class Desktop
{
    /// <summary>Combines owned regions, falling back to a rectangular bar if either union fails.</summary>
    /// <param name="region">First group.</param>
    /// <param name="middle">Middle group.</param>
    /// <param name="end">Last group with the emergency reveal button.</param>
    /// <returns>Combined region owned by the caller or zero for a rectangular bar.</returns>
    internal static nint JoinGroups(nint region, nint middle, nint end)
    {
        const int Union = 2;
        var first = CombineRgn(region, region, middle, Union);
        var second = CombineRgn(region, region, end, Union);
        _ = DeleteObject(middle);
        _ = DeleteObject(end);
        if (first == 0 || second == 0)
        {
            _ = DeleteObject(region);
            return 0;
        }

        return region;
    }

    /// <summary>Transfers an optional rounded region to a window. Windows owns it on success.</summary>
    /// <param name="window">Window to shape.</param>
    /// <param name="width">Physical width.</param>
    /// <param name="height">Physical height.</param>
    /// <param name="radius">Corner radius in pixels, or zero to remove a prior region.</param>
    internal static void RoundSurface(nint window, int width, int height, int radius)
    {
        var diameter = radius * Two;
        var region = radius > 0 ? CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter) : 0;
        ApplyRegion(window, region);
    }

    /// <summary>Uses Windows-owned clipping for popup edges and the spaces between menu groups.</summary>
    /// <param name="window">Window to update.</param>
    /// <param name="region">Owned region or zero to reset.</param>
    private static void ApplyRegion(nint window, nint region)
    {
        if (SetWindowRgn(window, region, 1) == 0 && region != 0)
        {
            _ = DeleteObject(region);
        }
    }

    /// <summary>Places the launcher, status and system controls in three separate rounded groups.</summary>
    /// <param name="strip">Display controls.</param>
    /// <param name="width">Available pixels across the monitor.</param>
    /// <param name="height">Available bar height.</param>
    private static void ArrangeGroups(DisplayStrip strip, int width, int height)
    {
        const int Outer = 8;
        const int Vertical = 4;
        const int Launcher = 160;
        const int Command = 114;
        const int Status = 290;
        const int RevealWidth = 218;
        var bar = strip.Header;
        var scale = strip.Colors;
        var left = scale.Scale(Outer);
        var top = scale.Scale(Vertical);
        var span = height - (top * Two);
        var launch = scale.Scale(Launcher);
        var button = scale.Scale(Command);
        var status = scale.Scale(Status);
        var reveal = scale.Scale(RevealWidth);
        var rightStart = width - left - reveal - (Two * button);
        var center = (width - status) / Two;
        Place(GetDlgItem(bar, (int)ShellPage.Search), left, top, launch, span);
        Place(GetDlgItem(bar, (int)ShellPage.Plans), left + launch, top, button, span);
        Place(GetDlgItem(bar, (int)ShellPage.Settings), left + launch + button, top, button, span);
        Place(GetDlgItem(bar, StatusButton), center, top, status, span);
        Place(GetDlgItem(bar, (int)ShellPage.Controls), rightStart, top, button, span);
        Place(GetDlgItem(bar, (int)ShellPage.Notifications), rightStart + button, top, button, span);
        Place(GetDlgItem(bar, RevealButton), width - left - reveal, top, reveal, span);
        var region = CreateRoundRectRgn(left, top, left + launch + (button * Two) + 1, top + span + 1, span, span);
        var middle = CreateRoundRectRgn(center, top, center + status + 1, top + span + 1, span, span);
        var end = CreateRoundRectRgn(rightStart, top, width - left + 1, top + span + 1, span, span);
        ApplyRegion(bar, JoinGroups(region, middle, end));
    }
}
