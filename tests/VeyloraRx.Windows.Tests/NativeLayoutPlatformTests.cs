// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies catalogue filtering and identity-safe placements with controlled stubs.</summary>
public sealed partial class NativeLayoutPlatformTests
{
    /// <summary>Defines a valid external task process.</summary>
    private const uint TaskProcess = 2;

    /// <summary>Defines a minimized target.</summary>
    private const long MinimizedTarget = 2;

    /// <summary>Defines an own-process target.</summary>
    private const long OwnTarget = 3;

    /// <summary>Defines another monitor's task.</summary>
    private const long OtherMonitor = 4;

    /// <summary>Defines another desktop's task.</summary>
    private const long OtherDesktop = 5;

    /// <summary>Defines the eligible target.</summary>
    private const long EligibleTarget = 6;

    /// <summary>Defines a preferred launcher anchor.</summary>
    private const int Anchor = 7;

    /// <summary>Defines expected asynchronous placement flags.</summary>
    private const uint AsyncFlags = 4;

    /// <summary>Rejects recycled process and thread identities during arrange and undo.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsRecycledPlacementTargets()
    {
        var windows = new FakeNativeApi();
        var api = new FakeLayoutApi();
        using var platform = new NativeLayoutPlatform(api, new(new NativeWindowSystem(windows)), new FakeDesktopPlatform());
        var workspace = platform.Capture(0);
        var target = workspace.Targets[0];
        var rectangle = workspace.Area;
        windows.Creation++;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
        windows.Creation = target.Window.ProcessStartTime;
        windows.ThreadId++;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
        windows.ThreadId = target.Window.ThreadId;
        await Assert.That(platform.Restore(in target)).IsTrue();
    }

    /// <summary>Checks current workspace membership and monitor selection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FiltersCurrentWorkspace()
    {
        var task = new WindowItem(EligibleTarget, TaskProcess, "Task", "task", "task.exe", false, false) { ProcessStartTime = 1, ThreadId = 1 };
        var system = new FakeWindowSystem
        {
            Items =
            [
                task with { Handle = MinimizedTarget, IsMinimized = true }, task with { Handle = OwnTarget, ProcessId = (uint)Environment.ProcessId },
                task with { Handle = OtherMonitor }, task with { Handle = OtherDesktop }, task,
            ],
        };
        var api = new FakeLayoutApi { OtherMonitorWindow = OtherMonitor };
        var desktops = new FakeDesktopPlatform { HiddenWindow = OtherDesktop };
        using var platform = new NativeLayoutPlatform(api, new(system), desktops);
        var workspace = platform.Capture(Anchor);
        await Assert.That(workspace.Targets.Count).IsEqualTo(1);
        await Assert.That(workspace.Targets[0].Window).IsEqualTo(task);
        await Assert.That(api.CapturedAnchor).IsEqualTo((long)Anchor);
        await Assert.That(workspace.OffsetX).IsEqualTo(1);
        await Assert.That(workspace.OffsetY).IsEqualTo(1);
        api.ValidAnchor = false;
        _ = platform.Capture(Anchor);
        await Assert.That(api.CapturedAnchor).IsEqualTo(1L);
        _ = platform.Capture(0);
        await Assert.That(api.CapturedAnchor).IsEqualTo(1L);
        api.PlacementAvailable = false;
        await Assert.That(platform.Capture(0).Targets.Count).IsEqualTo(0);
        api.MonitorAvailable = false;
        await Assert.That(platform.Capture(0).Area).IsEqualTo(default(LayoutRectangle));
    }

    /// <summary>Rejects incomplete identities before partitioning and when replaying a stale snapshot.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsIncompleteWorkspace()
    {
        var system = new FakeWindowSystem();
        var task = system.Items[0];
        var missingStart = task with { Handle = OtherMonitor, ProcessStartTime = 0 };
        var missingThread = task with { Handle = OtherDesktop, ThreadId = 0 };
        system.Items = [missingStart, task, missingThread];
        var api = new FakeLayoutApi();
        using var platform = new NativeLayoutPlatform(api, new(system), new FakeDesktopPlatform());
        var workspace = platform.Capture(0);
        await Assert.That(workspace.Targets.Count).IsEqualTo(1);
        await Assert.That(workspace.Targets[0].Window).IsEqualTo(task);
        var target = workspace.Targets[0] with { Window = missingStart };
        var area = workspace.Area;
        await Assert.That(platform.Apply(in target, in area, workspace)).IsFalse();
        target = target with { Window = missingThread };
        await Assert.That(platform.Restore(in target)).IsFalse();
        await Assert.That(api.PlacementCount).IsEqualTo(0);
        api.Placement = default;
        await Assert.That(platform.Capture(0).Targets.Count).IsEqualTo(0);
        api.Information = default;
        await Assert.That(platform.Capture(0).Area).IsEqualTo(default(LayoutRectangle));
        api.MonitorHandle = 0;
        await Assert.That(platform.Capture(0).Targets.Count).IsEqualTo(0);
    }

    /// <summary>Checks coordinate conversion and identity checks before applying or restoring.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AppliesOnlyMatchingTasks()
    {
        var api = new FakeLayoutApi();
        var desktops = new FakeDesktopPlatform();
        using var platform = new NativeLayoutPlatform(api, new(new FakeWindowSystem()), desktops);
        var workspace = platform.Capture(0);
        var target = workspace.Targets[0];
        var rectangle = workspace.Area;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsTrue();
        await Assert.That(api.Applied.NormalPosition.Left).IsEqualTo(rectangle.Left - workspace.OffsetX);
        await Assert.That(api.Applied.NormalPosition.Top).IsEqualTo(rectangle.Top - workspace.OffsetY);
        await Assert.That(api.Applied.ShowCommand).IsEqualTo(AsyncFlags);
        await Assert.That(api.Applied.Flags).IsEqualTo(AsyncFlags);
        var screenTarget = target with { ScreenCoordinates = true, Placement = target.Placement with { Flags = 0 } };
        await Assert.That(platform.Apply(in screenTarget, in rectangle, workspace)).IsTrue();
        await Assert.That(api.Applied.NormalPosition.Left).IsEqualTo(rectangle.Left);
        await Assert.That(api.Applied.NormalPosition.Bottom).IsEqualTo(rectangle.Bottom);
        await Assert.That(platform.Restore(in target)).IsTrue();
        await Assert.That(api.Applied.NormalPosition).IsEqualTo(target.Placement.NormalPosition);
        await Assert.That(api.Applied.MinimumPosition.X).IsEqualTo(-1);
        await Assert.That(api.Applied.MinimumPosition.Y).IsEqualTo(-1);
        await Assert.That(api.Applied.MaximumPosition.X).IsEqualTo(1);
        await Assert.That(api.Applied.MaximumPosition.Y).IsEqualTo(1);
        await Assert.That(api.Applied.Flags).IsEqualTo(target.Placement.Flags | AsyncFlags);
        var otherWorkspace = workspace with { Monitor = workspace.Monitor + 1, OffsetX = 0, OffsetY = 0 };
        await Assert.That(platform.Apply(in target, in rectangle, otherWorkspace)).IsFalse();
        api.Accepted = false;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
        api.ProcessId = 0;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
        api.ProcessId = TaskProcess;
        api.Minimized = true;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        api.Minimized = false;
        api.OtherMonitorWindow = target.Window.Handle;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        api.OtherMonitorWindow = 0;
        desktops.Result = false;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        var invalid = target with { Window = target.Window with { ProcessId = 0 } };
        await Assert.That(platform.Restore(in invalid)).IsFalse();
        invalid = target with { Window = target.Window with { ProcessId = (uint)Environment.ProcessId } };
        await Assert.That(platform.Restore(in invalid)).IsFalse();
    }
}
