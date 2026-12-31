// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies single-task snapping and its shared one-level undo session.</summary>
public sealed partial class WindowLayoutsTests
{
    /// <summary>Defines an unsupported snap zone.</summary>
    private const SnapZone InvalidZone = (SnapZone)99;

    /// <summary>Rejects missing identity, invalid requests and failed placement without losing prior undo.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Snap_PreservesPriorUndoOnFailure()
    {
        foreach (var result in ProbeSnapSession())
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Checks the public null contract.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Snap_RejectsNullTask()
    {
        using var session = new WindowLayouts(new FakeLayoutPlatform(), Environment.CurrentManagedThreadId);
        await Assert.That(() => session.Snap(null!, SnapZone.Fill)).Throws<ArgumentNullException>();
    }

    /// <summary>Exercises thread-affine operations before asynchronous assertions.</summary>
    /// <returns>The session contract outcomes.</returns>
    private static List<bool> ProbeSnapSession()
    {
        var item = new WindowItem(1, TaskProcess, "Task", "task", "task.exe", false, false) { ProcessStartTime = 1, ThreadId = 1 };
        var target = new LayoutTarget(item, default, false);
        var platform = new FakeLayoutPlatform { Workspace = new(1, new(Left, Top, Right, Bottom), 0, 0, [target]) };
        var session = new WindowLayouts(platform, Environment.CurrentManagedThreadId);
        var results = new List<bool>
        {
            session.Snap(item, SnapZone.Left),
            platform.Anchor == item.Handle,
            platform.Applied[0] == new LayoutRectangle(Left, Top, -1, Bottom),
            !session.Snap(item, InvalidZone),
            !session.Snap(item with { Handle = 0 }, SnapZone.Fill),
            !session.Snap(item with { ProcessId = 0 }, SnapZone.Fill),
            !session.Snap(item with { ProcessStartTime = 0 }, SnapZone.Fill),
            !session.Snap(item with { ThreadId = 0 }, SnapZone.Fill),
        };
        platform.FailedHandle = item.Handle;
        results.Add(!session.Snap(item, SnapZone.Right));
        platform.FailedHandle = 0;
        var workspace = platform.Workspace;
        platform.Workspace = workspace with { Targets = [] };
        results.Add(!session.Snap(item, SnapZone.Fill));
        platform.Workspace = workspace with { Targets = [target, target] };
        results.Add(!session.Snap(item, SnapZone.Fill));
        platform.Workspace = workspace with { Targets = [target with { Window = item with { Handle = TaskProcess } }] };
        results.Add(!session.Snap(item, SnapZone.Fill));
        platform.Workspace = workspace with { Area = new(0, 0, 1, 1) };
        results.Add(!session.Snap(item, SnapZone.Left));
        results.Add(session.Undo() == 1);
        results.Add(platform.Restored[0] == target);
        results.Add(session.Undo() == 0);
        platform.Workspace = workspace;
        results.Add(session.Arrange(WindowLayoutKind.Columns) == 1);
        var replacement = target with { Placement = new() { Flags = 1 } };
        platform.Workspace = workspace with { Targets = [replacement] };
        results.Add(session.Snap(item, SnapZone.Fill));
        results.Add(session.Undo() == 1);
        results.Add(platform.Restored[^1] == replacement);
        var wrongThread = new WindowLayouts(platform, Environment.CurrentManagedThreadId + 1);
        results.Add(!wrongThread.Snap(item, SnapZone.Fill));
        wrongThread.Dispose();
        session.Dispose();
        results.Add(!session.Snap(item, SnapZone.Fill));
        return results;
    }
}
