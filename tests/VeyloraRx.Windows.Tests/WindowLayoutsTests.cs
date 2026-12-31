// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies exact perimeter geometry and session-local undo without native movement.</summary>
public sealed partial class WindowLayoutsTests
{
    /// <summary>Defines a negative horizontal origin.</summary>
    private const int Left = -103;

    /// <summary>Defines a negative vertical origin.</summary>
    private const int Top = -51;

    /// <summary>Defines an odd-width right perimeter.</summary>
    private const int Right = 102;

    /// <summary>Defines an odd-height bottom perimeter.</summary>
    private const int Bottom = 50;

    /// <summary>Defines a balanced grid population.</summary>
    private const int MaximumCount = 7;

    /// <summary>Defines a task process.</summary>
    private const uint TaskProcess = 2;

    /// <summary>Defines an unsupported layout value.</summary>
    private const WindowLayoutKind InvalidKind = (WindowLayoutKind)99;

    /// <summary>Checks shared integer boundaries without gaps or overlap.</summary>
    /// <param name="kind">The requested partition.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(WindowLayoutKind.Columns)]
    [Arguments(WindowLayoutKind.Rows)]
    [Arguments(WindowLayoutKind.Grid)]
    public async Task PartitionsOddNegativeWorkspace(WindowLayoutKind kind)
    {
        var area = new LayoutRectangle(Left, Top, Right, Bottom);
        for (var count = 1; count <= MaximumCount; count++)
        {
            var rectangles = WindowLayoutGeometry.Create(kind, in area, count);
            await Assert.That(rectangles.Length).IsEqualTo(count);
            long covered = 0;
            for (var index = 0; index < rectangles.Length; index++)
            {
                var rectangle = rectangles[index];
                await Assert.That(rectangle.Left >= Left && rectangle.Right <= Right && rectangle.Top >= Top && rectangle.Bottom <= Bottom).IsTrue();
                await Assert.That(rectangle.Right > rectangle.Left && rectangle.Bottom > rectangle.Top).IsTrue();
                covered += ((long)rectangle.Right - rectangle.Left) * (rectangle.Bottom - rectangle.Top);
                for (var other = 0; other < index; other++)
                {
                    var previous = rectangles[other];
                    var overlaps = Math.Max(rectangle.Left, previous.Left) < Math.Min(rectangle.Right, previous.Right)
                        && Math.Max(rectangle.Top, previous.Top) < Math.Min(rectangle.Bottom, previous.Bottom);
                    await Assert.That(overlaps).IsFalse();
                }
            }

            await Assert.That(covered).IsEqualTo(((long)Right - Left) * (Bottom - Top));
        }
    }

    /// <summary>Checks rejected geometry and overflow-safe extreme perimeters.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HandlesInvalidAndExtremeGeometry()
    {
        var area = new LayoutRectangle(Left, Top, Right, Bottom);
        await Assert.That(WindowLayoutGeometry.Create(WindowLayoutKind.Columns, in area, 0).Length).IsEqualTo(0);
        await Assert.That(WindowLayoutGeometry.Create(WindowLayoutKind.Columns, in area, -1).Length).IsEqualTo(0);
        await Assert.That(WindowLayoutGeometry.Create(InvalidKind, in area, 1).Length).IsEqualTo(0);
        var invalidWidth = area with { Right = area.Left };
        await Assert.That(WindowLayoutGeometry.Create(WindowLayoutKind.Grid, in invalidWidth, 1).Length).IsEqualTo(0);
        var invalidHeight = area with { Bottom = area.Top };
        await Assert.That(WindowLayoutGeometry.Create(WindowLayoutKind.Grid, in invalidHeight, 1).Length).IsEqualTo(0);
        var extreme = new LayoutRectangle(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue);
        var partition = WindowLayoutGeometry.Create(WindowLayoutKind.Grid, in extreme, MaximumCount);
        await Assert.That(partition[0].Left).IsEqualTo(int.MinValue);
        await Assert.That(partition[^1].Right).IsEqualTo(int.MaxValue);
        await Assert.That(partition[^1].Bottom).IsEqualTo(int.MaxValue);
        var translated = area with { Left = Left + 1, Top = Top + 1, Right = Right + 1, Bottom = Bottom + 1 };
        var translatedPartition = WindowLayoutGeometry.Create(WindowLayoutKind.Grid, in translated, MaximumCount);
        await Assert.That(translatedPartition[0].Left).IsEqualTo(Left + 1);
        await Assert.That(translatedPartition[0].Top).IsEqualTo(Top + 1);
        await Assert.That(translatedPartition[^1].Right).IsEqualTo(Right + 1);
        await Assert.That(translatedPartition[^1].Bottom).IsEqualTo(Bottom + 1);
    }

    /// <summary>Checks undo eligibility, partial failures, thin cells and UI-thread ownership.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetainsOnlySuccessfulUndoTargets()
    {
        foreach (var result in ProbeSession())
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Runs a complete fake session before any asynchronous continuation.</summary>
    /// <returns>The session contract results.</returns>
    private static List<bool> ProbeSession()
    {
        const int count = 2;
        var first = new LayoutTarget(new(1, TaskProcess, "First", "first", "first.exe", false, false), default, false);
        var second = first with { Window = first.Window with { Handle = count } };
        var platform = new FakeLayoutPlatform { Workspace = new(1, new(Left, Top, Right, Bottom), 0, 0, [first, second]) };
        var session = new WindowLayouts(platform, Environment.CurrentManagedThreadId);
        var results = new List<bool> { session.Arrange(InvalidKind) == 0, session.Undo() == 0, session.Arrange(WindowLayoutKind.Columns, count) == count, platform.Anchor == count };
        session.ForgetWindow(count + 1);
        platform.FailedHandle = count;
        results.Add(session.Undo() == 1);
        results.Add(session.Undo() == 0);
        results.Add(session.Arrange(WindowLayoutKind.Rows) == 1);
        platform.FailedHandle = 1;
        results.Add(session.Undo() == 0);
        platform.FailedHandle = 0;
        results.Add(session.Arrange(WindowLayoutKind.Grid) == count);
        session.ForgetWindow(1);
        results.Add(session.Undo() == 1 && platform.Restored[^1] == second);
        results.Add(session.Arrange(WindowLayoutKind.Grid) == count);
        platform.DuringApply = session.ForgetWindow;
        var prior = platform.Applied.Count;
        results.Add(session.Arrange(WindowLayoutKind.Grid) == 0);
        results.Add(platform.Applied.Count == prior + 1);
        results.Add(session.Undo() == 1 && platform.Restored[^1] == second);
        platform.DuringApply = null;
        results.Add(session.Arrange(WindowLayoutKind.Grid) == count);
        platform.Workspace = platform.Workspace with { Targets = [] };
        results.Add(session.Arrange(WindowLayoutKind.Rows) == 0);
        results.Add(session.Undo() == count);
        platform.Workspace = platform.Workspace with { Area = new(0, 0, 1, 1), Targets = [first, second] };
        results.Add(session.Arrange(WindowLayoutKind.Columns) == 1);
        results.Add(session.Arrange(WindowLayoutKind.Rows) == 1);
        session.Dispose();
        session.ForgetWindow(1);
        session.Dispose();
        results.Add(platform.Disposed);
        results.Add(session.Arrange(WindowLayoutKind.Grid) == 0);
        results.Add(session.Undo() == 0);
        var wrongPlatform = new FakeLayoutPlatform();
        var wrongThread = new WindowLayouts(wrongPlatform, Environment.CurrentManagedThreadId + 1);
        results.Add(wrongThread.Arrange(WindowLayoutKind.Columns) == 0);
        results.Add(wrongThread.Undo() == 0);
        wrongThread.Dispose();
        results.Add(!wrongPlatform.Disposed);
        return results;
    }
}
