// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies direct selected-task capture and placement validation.</summary>
public sealed partial class NativeLayoutPlatformTests
{
    /// <summary>Defines the selected task executable.</summary>
    private const string SnapExecutable = "task.exe";

    /// <summary>Captures the selected monitor and original placement without enumerating unrelated tasks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaptureTask_AvoidsWindowEnumerationAndPreservesPlacement()
    {
        var windows = new FakeNativeApi { EnumerationResult = 0 };
        var item = new WindowItem(1, TaskProcess, "Task", "task", SnapExecutable, false, false) { ProcessStartTime = windows.Creation, ThreadId = windows.ThreadId };
        var api = new FakeLayoutApi();
        using var platform = new NativeLayoutPlatform(api, new(new NativeWindowSystem(windows)), new FakeDesktopPlatform());
        var workspace = platform.Capture(item);
        await Assert.That(workspace.Targets.Count).IsEqualTo(1);
        var target = workspace.Targets[0];
        await Assert.That(target.Window).IsEqualTo(item);
        await Assert.That(target.Placement).IsEqualTo(api.Placement);
        await Assert.That(workspace.Monitor).IsEqualTo(api.MonitorHandle);
        await Assert.That(workspace.OffsetX).IsEqualTo(1);
        await Assert.That(workspace.OffsetY).IsEqualTo(1);
        var rectangle = workspace.Area;
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsTrue();
        await Assert.That(platform.Restore(in target)).IsTrue();
        await Assert.That(api.Applied).IsEqualTo(api.Placement with { Flags = api.Placement.Flags | AsyncFlags });
        windows.Creation++;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
        windows.Creation = item.ProcessStartTime;
        windows.ThreadId++;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Apply(in target, in rectangle, workspace)).IsFalse();
        await Assert.That(platform.Restore(in target)).IsFalse();
    }

    /// <summary>Rejects unknown desktop membership for snap and undo, preserving prior undo on failed snap.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Snap_RequiresConfirmedDesktopMembership()
    {
        foreach (var result in ProbeDesktopMembership())
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Rejects incomplete identity and unavailable or unrelated native targets.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaptureTask_RejectsMissingIdentityAndUnavailableTargets()
    {
        var windows = new FakeNativeApi();
        var item = new WindowItem(1, TaskProcess, "Task", "task", SnapExecutable, false, false) { ProcessStartTime = windows.Creation, ThreadId = windows.ThreadId };
        var api = new FakeLayoutApi();
        var desktops = new FakeDesktopPlatform();
        using var platform = new NativeLayoutPlatform(api, new(new NativeWindowSystem(windows)), desktops);
        await Assert.That(platform.Capture(item with { ProcessStartTime = 0 }).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Capture(item with { ThreadId = 0 }).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Capture(item with { Handle = 0 }).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Capture(item with { ProcessId = 0 }).Targets.Count).IsEqualTo(0);
        await Assert.That(platform.Capture(item with { ProcessId = (uint)Environment.ProcessId }).Targets.Count).IsEqualTo(0);
        api.ValidAnchor = false;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        api.ValidAnchor = true;
        api.ProcessId = 0;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        api.ProcessId = TaskProcess;
        windows.ProcessId = 0;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        windows.ProcessId = TaskProcess;
        windows.TimesResult = 0;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        windows.TimesResult = 1;
        api.Minimized = true;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        api.Minimized = false;
        desktops.Result = false;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        desktops.Result = true;
        api.MonitorHandle = 0;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        api.MonitorHandle = 1;
        api.MonitorAvailable = false;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        api.MonitorAvailable = true;
        api.PlacementAvailable = false;
        await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
    }

    /// <summary>Rejects invalid original placements and malformed monitor work areas.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaptureTask_RejectsInvalidPlacementsAndWorkAreas()
    {
        var windows = new FakeNativeApi();
        var item = new WindowItem(1, TaskProcess, "Task", "task", SnapExecutable, false, false) { ProcessStartTime = windows.Creation, ThreadId = windows.ThreadId };
        var api = new FakeLayoutApi();
        using var platform = new NativeLayoutPlatform(api, new(new NativeWindowSystem(windows)), new FakeDesktopPlatform());
        var placement = api.Placement;
        var invalidPlacements = new[]
        {
            placement with { Length = 0 },
            placement with { NormalPosition = placement.NormalPosition with { Right = 0 } },
            placement with { NormalPosition = placement.NormalPosition with { Bottom = 0 } },
        };
        foreach (var invalid in invalidPlacements)
        {
            api.Placement = invalid;
            await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
            var target = new LayoutTarget(item, invalid, false);
            await Assert.That(platform.Restore(in target)).IsFalse();
        }

        api.Placement = placement;
        var information = api.Information;
        var work = information.Work;
        var invalidAreas = new[]
        {
            information with { Work = work with { Right = 0 } },
            information with { Work = work with { Bottom = 0 } },
            information with { Work = work with { Left = int.MinValue } },
            information with { Work = work with { Top = int.MinValue } },
            information with { Monitor = information.Monitor with { Left = int.MinValue } },
            information with { Monitor = information.Monitor with { Top = int.MinValue } },
            information with { Monitor = information.Monitor with { Right = 0 } },
            information with { Monitor = information.Monitor with { Bottom = 0 } },
        };
        foreach (var invalid in invalidAreas)
        {
            api.Information = invalid;
            await Assert.That(platform.Capture(item).Targets.Count).IsEqualTo(0);
        }
    }

    /// <summary>Rejects requested rectangles outside the work area or native coordinate range.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Apply_RejectsInvalidRequestedRectangles()
    {
        var api = new FakeLayoutApi();
        using var platform = new NativeLayoutPlatform(api, new(new FakeWindowSystem()), new FakeDesktopPlatform());
        var workspace = platform.Capture(0);
        var target = workspace.Targets[0];
        var rectangle = workspace.Area;
        var invalidRectangles = new[]
        {
            rectangle with { Right = rectangle.Left },
            rectangle with { Bottom = rectangle.Top },
            rectangle with { Left = rectangle.Left - 1 },
            rectangle with { Top = rectangle.Top - 1 },
            rectangle with { Right = rectangle.Right + 1 },
            rectangle with { Bottom = rectangle.Bottom + 1 },
        };
        foreach (var invalid in invalidRectangles)
        {
            await Assert.That(platform.Apply(in target, in invalid, workspace)).IsFalse();
        }

        var invalidTarget = target with { Placement = target.Placement with { Length = 0 } };
        await Assert.That(platform.Apply(in invalidTarget, in rectangle, workspace)).IsFalse();
        var extreme = new LayoutRectangle(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue);
        var extremeWorkspace = workspace with { Area = extreme, OffsetX = 1, OffsetY = 0 };
        await Assert.That(platform.Apply(in target, in extreme, extremeWorkspace)).IsFalse();
        extremeWorkspace = extremeWorkspace with { OffsetX = -1 };
        await Assert.That(platform.Apply(in target, in extreme, extremeWorkspace)).IsFalse();
        extremeWorkspace = extremeWorkspace with { OffsetX = 0, OffsetY = 1 };
        await Assert.That(platform.Apply(in target, in extreme, extremeWorkspace)).IsFalse();
        extremeWorkspace = extremeWorkspace with { OffsetY = -1 };
        await Assert.That(platform.Apply(in target, in extreme, extremeWorkspace)).IsFalse();
        extremeWorkspace = extremeWorkspace with { OffsetY = 0 };
        await Assert.That(platform.Apply(in target, in extreme, extremeWorkspace)).IsTrue();
    }

    /// <summary>Exercises thread-affine placement using only fake desktop and window calls.</summary>
    /// <returns>The confirmed membership contract outcomes.</returns>
    private static List<bool> ProbeDesktopMembership()
    {
        var windows = new FakeNativeApi();
        var item = new WindowItem(1, TaskProcess, "Task", "task", SnapExecutable, false, false) { ProcessStartTime = windows.Creation, ThreadId = windows.ThreadId };
        var api = new FakeLayoutApi();
        var desktop = new FakeDesktopApi { Current = 1 };
        var platform = new NativeLayoutPlatform(api, new(new NativeWindowSystem(windows)), new VirtualDesktopPlatform(desktop));
        using var session = new WindowLayouts(platform, Environment.CurrentManagedThreadId);
        var results = new List<bool> { session.Snap(item, SnapZone.Fill), api.PlacementCount == 1 };
        desktop.CurrentResult = -1;
        results.Add(!session.Snap(item, SnapZone.Fill));
        results.Add(api.PlacementCount == 1);
        desktop.CurrentResult = 0;
        results.Add(session.Undo() == 1);
        results.Add(session.Snap(item, SnapZone.Fill));
        var count = api.PlacementCount;
        desktop.Current = 0;
        results.Add(!session.Snap(item, SnapZone.Fill));
        results.Add(session.Undo() == 0);
        results.Add(api.PlacementCount == count);
        desktop.Current = 1;
        var workspace = platform.Capture(item);
        var target = workspace.Targets[0];
        var rectangle = workspace.Area;
        desktop.CurrentResult = -1;
        results.Add(!platform.Apply(in target, in rectangle, workspace));
        results.Add(!platform.Restore(in target));
        results.Add(api.PlacementCount == count);
        return results;
    }
}
