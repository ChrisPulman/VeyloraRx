// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies monitor routing on an isolated window station.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Exercises both the stack and pooled paths, including a nested window update.</summary>
    /// <param name="count">Number of synthetic tasks.</param>
    /// <returns>Monitor query counts before and after display removal.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(128)]
    [Arguments(129)]
    [Arguments(1024)]
    public async Task SingleMonitorLookupPerTask(int count)
    {
        var trace = await SessionTrace(() => CheckMonitorQueries(count));
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Checks that a fullscreen task only suppresses its current display.</summary>
    /// <returns>Observed header visibility through a monitor move and unknown ownership.</returns>
    [Test]
    public async Task FullscreenTaskChangesMonitor()
    {
        var trace = await SessionTrace(CheckFullscreenMove);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Counts lookups independently of monitor enumeration and workspace tracking.</summary>
    /// <param name="count">Number of tasks to project.</param>
    /// <returns>One call per task, a coalesced replay and no calls after removing the secondary.</returns>
    private static List<string> CheckMonitorQueries(int count)
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var (primary, secondary) = FixtureScreens();
        DisplayMonitor[] screens = [primary, secondary];
        var windows = new WindowItem[count];
        for (var index = 0; index < windows.Length; index++)
        {
            windows[index] = new(index + 1, 1, "Fixture", string.Empty, string.Empty, false, false);
        }

        var calls = 0;
        nint nested = 0;
        nint Owner(nint handle)
        {
            _ = Interlocked.Increment(ref calls);
            if (nested != 0)
            {
                var bar = nested;
                nested = 0;
                _ = SendMessage(bar, ForegroundEvent, 0, 0);
                model.Windows = windows;
            }

            return (nint)((handle & 1) == 0 ? primary.Handle : secondary.Handle);
        }

        using var host = new Desktop(model, recovery) { EnumerateDisplays = () => screens, MonitorForWindow = Owner, Foreground = static () => 0 };
        host.Prepare(true);
        model.Windows = windows;
        calls = 0;
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        var trace = new List<string> { (Volatile.Read(ref calls) == count).ToString() };
        calls = 0;
        nested = host.Bar;
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        trace.Add((Volatile.Read(ref calls) == count + count).ToString());
        screens = [primary];
        calls = 0;
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        trace.Add((Volatile.Read(ref calls) == 0 && FindWindow(HostClass, OtherBarTitle) == 0).ToString());
        return trace;
    }

    /// <summary>Moves a private popup from the primary display to the negative-origin monitor.</summary>
    /// <returns>Visibility of the two native headers.</returns>
    private static List<string> CheckFullscreenMove()
    {
        const uint Popup = 0x80000000;
        const uint NoActivation = 0x10;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var (primary, secondary) = FixtureScreens();
        var owner = (nint)primary.Handle;
        using var task = new OwnedWindow(CreateWindowEx(0, HostClass, "Moving task", Popup, 0, 0, primary.Bounds.Right, primary.Bounds.Bottom, 0, 0, 0, 0));
        using var host = new Desktop(model, recovery) { EnumerateDisplays = () => [primary, secondary], MonitorForWindow = _ => owner };
        host.Prepare(true);
        model.Windows = [new(task.Window, (uint)Environment.ProcessId, "Moving task", string.Empty, string.Empty, false, true)];
        model.State.Close();
        var other = FindWindow(HostClass, OtherBarTitle);
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        var trace = new List<string> { (IsWindowVisible(host.Bar) == 0 && IsWindowVisible(other) != 0).ToString() };
        var area = secondary.Bounds;
        _ = SetWindowPos(task.Window, 0, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, NoActivation);
        owner = (nint)secondary.Handle;
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        trace.Add((IsWindowVisible(host.Bar) != 0 && IsWindowVisible(other) == 0).ToString());
        owner = 0;
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        trace.Add((IsWindowVisible(host.Bar) != 0 && IsWindowVisible(other) != 0).ToString());
        return trace;
    }
}
