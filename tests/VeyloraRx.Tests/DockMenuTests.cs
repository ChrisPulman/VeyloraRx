// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks native task menus without posting close messages to external windows.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Exercises individual, grouped, dismissed and stale context commands.</summary>
    /// <returns>Recorded safe close requests.</returns>
    [Test]
    public async Task DockCloseRequests()
    {
        var trace = await SessionTrace(ExerciseTaskPopup);
        await Assert.That(trace).IsEqualTo("close:10|close:20|close:10|close:20");
    }

    /// <summary>Group commands stay on the selected monitor even when unrelated windows share the executable.</summary>
    /// <returns>Only the local group is eligible.</returns>
    [Test]
    public async Task DockGroupMonitors()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var model = new ShellModel(root.Path, root.Path);
            using var recovery = new RecoverySession(new NoTakeover());
            var (primary, secondary) = FixtureScreens();
            model.Save(model.Settings with { Displays = "All" });
            const int Outside = 30;
            const int Local = 20;
            const int Pair = 2;
            using var host = new Desktop(model, recovery)
            {
                EnumerateDisplays = () => [primary, secondary],
                MonitorForWindow = handle => (nint)(handle == Outside ? secondary.Handle : primary.Handle),
            };
            host.Prepare(true);
            var first = new WindowItem(1, 1, "First", "group", string.Empty, false, false);
            model.Windows = [first, first with { Handle = Local }, first with { Handle = Outside }];
            var targets = host.CaptureGroup(first, Pair, primary.Handle);
            return [(targets.Count == Pair && targets[1].Handle == Local).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True");
    }

    /// <summary>Simulates a taskbar with two related windows and a separate app.</summary>
    /// <returns>Calls on the isolated window system.</returns>
    private static List<string> ExerciseTaskPopup()
    {
        const int First = 10;
        const int Second = 20;
        const int Other = 30;
        const int GroupCommand = 3;
        const int SecondCommand = 2;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var windows = new RoutingWindows();
        var choice = 1;
        var fail = false;
        var stale = false;
        var first = new WindowItem(First, 1, "A & B", "fixture", string.Empty, false, true);
        var second = first with { Handle = Second, IsActive = false };
        var other = second with { Handle = Other, ApplicationId = "other" };
        using var host = new Desktop(model, recovery, new WindowCatalog(windows))
        {
            EnumerateDisplays = static () => [FixtureScreens().Primary],
            CreateFileMenu = () => fail ? 0 : CreatePopupMenu(),
            TrackFileMenu = (_, _, _, _, owner, _) =>
            {
                _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)GetDlgItem(owner, ThemedTask), -1);
                if (stale)
                {
                    model.Windows = [other];
                    _ = SendMessage(FindWindow(HostClass, HostTitle), ApplyLayout, 0, 0);
                }

                return choice;
            },
        };
        host.Prepare(true);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        void Show(int point = -1) => _ = SendMessage(dock, Desktop.FileContextMessage, (nuint)GetDlgItem(dock, ThemedTask), point);
        void RefreshDock() => _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        model.Windows = [first];
        RefreshDock();
        CheckNonTaskClicks(dock);
        Show();
        choice = 0;
        Show(0);
        fail = true;
        Show();
        fail = false;
        model.Windows = [first, second, other];
        RefreshDock();
        choice = SecondCommand;
        Show();
        choice = GroupCommand;
        Show();
        stale = true;
        choice = 1;
        Show();
        model.Windows = [first, second];
        RefreshDock();
        model.Windows = [first];
        Show();
        return windows.Calls;
    }

    /// <summary>Background and toolbar messages must never target a task.</summary>
    /// <param name="dock">Isolated application dock.</param>
    private static void CheckNonTaskClicks(nint dock)
    {
        _ = SendMessage(dock, Desktop.FileContextMessage, (nuint)dock, -1);
        _ = SendMessage(dock, Desktop.FileContextMessage, (nuint)GetDlgItem(dock, Desktop.DesktopsButton), -1);
    }
}
