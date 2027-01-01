// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;

namespace VeyloraRx.Tests;

/// <summary>Checks task capacity independently of the compact visible width.</summary>
public sealed class DockStyleTests
{
    /// <summary>Preserves task access on wide displays and bounds tiny displays safely.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FitsTasksBeforeCompacting()
    {
        const int Wide = 1600;
        const int Medium = 400;
        const int Tiny = 16;
        const int Tile = 44;
        const int Padding = 8;
        const int MediumCapacity = 4;
        const int DesktopIcon = 24;
        const int MacIcon = 48;
        const int PlasmaRadius = 10;
        await Assert.That(DockStyle.Capacity(Wide, Tile, Padding)).IsEqualTo(DisplayStrip.Capacity);
        await Assert.That(DockStyle.Capacity(Medium, Tile, Padding)).IsEqualTo(MediumCapacity);
        await Assert.That(DockStyle.Capacity(Tiny, Tile, Padding)).IsEqualTo(0);
        await Assert.That(DockStyle.Populated([default, new("app.exe", null, 0), default])).IsEqualTo(1);
        await Assert.That(DockStyle.Populated([])).IsEqualTo(0);
        await Assert.That(DockStyle.For(ThemeFamily.Windows).Icon).IsEqualTo(DesktopIcon);
        await Assert.That(DockStyle.For(ThemeFamily.Mac).Icon).IsEqualTo(MacIcon);
        await Assert.That(DockStyle.For(ThemeFamily.Plasma).Radius).IsEqualTo(PlasmaRadius);
    }
}
