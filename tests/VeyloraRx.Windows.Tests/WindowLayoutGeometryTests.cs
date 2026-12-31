// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies exact snap perimeters used by placement and UI previews.</summary>
public sealed class WindowLayoutGeometryTests
{
    /// <summary>Defines an unsupported snap zone.</summary>
    private const SnapZone InvalidZone = (SnapZone)99;

    /// <summary>Checks every zone against exact odd-width negative-origin geometry.</summary>
    /// <param name="zone">The requested zone.</param>
    /// <param name="left">The expected left edge.</param>
    /// <param name="top">The expected top edge.</param>
    /// <param name="right">The expected right edge.</param>
    /// <param name="bottom">The expected bottom edge.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(SnapZone.Left, -103, -51, -1, 50)]
    [Arguments(SnapZone.Right, -1, -51, 102, 50)]
    [Arguments(SnapZone.TopLeft, -103, -51, -1, -1)]
    [Arguments(SnapZone.TopRight, -1, -51, 102, -1)]
    [Arguments(SnapZone.BottomLeft, -103, -1, -1, 50)]
    [Arguments(SnapZone.BottomRight, -1, -1, 102, 50)]
    [Arguments(SnapZone.LeftThird, -103, -51, -35, 50)]
    [Arguments(SnapZone.CenterThird, -35, -51, 33, 50)]
    [Arguments(SnapZone.RightThird, 33, -51, 102, 50)]
    [Arguments(SnapZone.Fill, -103, -51, 102, 50)]
    public async Task TrySnap_UsesSharedRoundedBoundaries(SnapZone zone, int left, int top, int right, int bottom)
    {
        const int workLeft = -103;
        const int workTop = -51;
        const int workRight = 102;
        const int workBottom = 50;
        var area = new LayoutRectangle(workLeft, workTop, workRight, workBottom);
        var success = WindowLayoutGeometry.TrySnap(zone, in area, out var rectangle);
        await Assert.That(success).IsTrue();
        await Assert.That(rectangle).IsEqualTo(new(left, top, right, bottom));
    }

    /// <summary>Rejects invalid and empty zones, retaining overflow-safe full-screen edges.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TrySnap_RejectsInvalidAndHandlesExtremeGeometry()
    {
        var area = new LayoutRectangle(0, 0, 1, 1);
        await Assert.That(WindowLayoutGeometry.TrySnap((SnapZone)(-1), in area, out _)).IsFalse();
        await Assert.That(WindowLayoutGeometry.TrySnap(InvalidZone, in area, out _)).IsFalse();
        var invalid = area with { Right = 0 };
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.Fill, in invalid, out _)).IsFalse();
        invalid = area with { Bottom = 0 };
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.Fill, in invalid, out _)).IsFalse();
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.Left, in area, out _)).IsFalse();
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.TopRight, in area, out _)).IsFalse();
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.CenterThird, in area, out _)).IsFalse();
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.Fill, in area, out var filled)).IsTrue();
        await Assert.That(filled).IsEqualTo(area);
        var extreme = new LayoutRectangle(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue);
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.BottomRight, in extreme, out var quarter)).IsTrue();
        await Assert.That(quarter).IsEqualTo(new(-1, -1, int.MaxValue, int.MaxValue));
        await Assert.That(WindowLayoutGeometry.TrySnap(SnapZone.RightThird, in extreme, out var third)).IsTrue();
        const int thirdBoundary = 715_827_882;
        await Assert.That(third).IsEqualTo(new(thirdBoundary, int.MinValue, int.MaxValue, int.MaxValue));
    }
}
