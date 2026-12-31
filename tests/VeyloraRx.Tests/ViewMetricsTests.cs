// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;

namespace VeyloraRx.Tests;

/// <summary>Specifies logical profiles and physical placement independently of Windows.</summary>
public sealed class ViewMetricsTests
{
    /// <summary>Resolves all named profiles and the default fallback.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="strip">Strip height.</param>
    /// <param name="row">Row height.</param>
    /// <param name="width">Panel width.</param>
    /// <param name="height">Panel height.</param>
    /// <param name="slot">Task slot width.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("Compact", 36, 36, 724, 510, 124)]
    [Arguments("Spacious", 56, 54, 978, 706, 196)]
    [Arguments("Balanced", 46, 44, 856, 592, 156)]
    [Arguments("unknown", 46, 44, 856, 592, 156)]
    public async Task Profiles(string name, int strip, int row, int width, int height, int slot) =>
        await Assert.That(ViewMetrics.Resolve(name)).IsEqualTo(new(strip, row, width, height, slot));

    /// <summary>Rounds once at the physical edge for common and fractional scale factors.</summary>
    /// <param name="logical">Logical pixels.</param>
    /// <param name="dpi">Effective DPI.</param>
    /// <param name="expected">Physical pixels.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(0, 96, 0)]
    [Arguments(1, 96, 1)]
    [Arguments(1, 144, 2)]
    [Arguments(3, 144, 5)]
    [Arguments(44, 144, 66)]
    [Arguments(44, 192, 88)]
    [Arguments(5, 120, 6)]
    public async Task Scaling(int logical, int dpi, int expected) =>
        await Assert.That(ViewMetrics.Scale(logical, dpi)).IsEqualTo(expected);

    /// <summary>Centers correctly on negative-origin monitors, shrinks to workareas and keeps positive dimensions.</summary>
    /// <param name="area">Workarea coordinates.</param>
    /// <param name="dpi">Effective DPI.</param>
    /// <param name="expected">Expected popup coordinates.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(new[] { -1920, -1080, 0, 0 }, 96, new[] { -1388, -836, -532, -244 })]
    [Arguments(new[] { -1920, 100, 0, 1180 }, 144, new[] { -1602, 196, -318, 1084 })]
    [Arguments(new[] { 0, 0, 400, 300 }, 96, new[] { 12, 46, 388, 254 })]
    [Arguments(new[] { -5, -3, 0, 0 }, 192, new[] { -3, -2, -2, -1 })]
    [Arguments(new[] { 10, 20, 10, 20 }, 96, new[] { 10, 20, 11, 21 })]
    public async Task Popups(int[] area, int dpi, int[] expected)
    {
        const int LastCoordinate = 3;
        const int RightCoordinate = 2;
        var actual = ViewMetrics.Resolve("Balanced").Popup(new(area[0], area[1], area[RightCoordinate], area[LastCoordinate]), dpi);
        await Assert.That(actual).IsEqualTo(new(expected[0], expected[1], expected[RightCoordinate], expected[LastCoordinate]));
    }

    /// <summary>Every density profile retains its preferred dimensions when enough space exists.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="width">Expected physical width.</param>
    /// <param name="height">Expected physical height.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("Compact", 1086, 765)]
    [Arguments("Balanced", 1284, 888)]
    [Arguments("Spacious", 1467, 1059)]
    public async Task ScaledProfiles(string name, int width, int height)
    {
        const int Dpi = 144;
        const int MonitorWidth = 3840;
        const int MonitorHeight = 2160;
        var popup = ViewMetrics.Resolve(name).Popup(new(-MonitorWidth, 0, 0, MonitorHeight), Dpi);
        await Assert.That(popup.Right - popup.Left).IsEqualTo(width);
        await Assert.That(popup.Bottom - popup.Top).IsEqualTo(height);
        await Assert.That(popup.Left < 0 && popup.Right <= 0).IsTrue();
    }
}
