// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Tests the live window card against an isolated shell and observed session.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Only a verified, current window reaches the thumbnail presenter.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task LivePreviewLifetime()
    {
        var trace = await SessionTrace(ExercisePreview);
        await Assert.That(trace).IsEqualTo("1|True|True|True|True|True|True|True");
    }

    /// <summary>Exercises current-desktop checks after shutdown or without a source.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task RequiresKnownDesktop()
    {
        var desktops = new VirtualDesktops(new RoutingDesktops(), Environment.CurrentManagedThreadId);
        var missing = desktops.IsKnownCurrent(0);
        var valid = desktops.IsKnownCurrent(1);
        desktops.Dispose();
        var disposed = desktops.IsKnownCurrent(1);
        await Assert.That(missing).IsFalse();
        await Assert.That(valid).IsTrue();
        await Assert.That(disposed).IsFalse();
    }

    /// <summary>Checks identity, position and privacy transitions without presenting other desktop content.</summary>
    /// <returns>The ordered observations.</returns>
    private static List<string> ExercisePreview()
    {
        const int Second = 2;
        const int MissingTime = 3;
        const int MissingWindow = 4;
        const int SessionLock = 7;
        const int SessionChange = 0x2B1;
        using var root = new SessionRoot();
        using var recovery = new RecoverySession(new NoTakeover());
        using var model = new ShellModel(root.Path, root.Path);
        var provider = new RoutingDesktops();
        var calls = 0;
        var card = false;
        using var host = new Desktop(model, recovery, new WindowCatalog(new RoutingWindows()), new VirtualDesktops(provider, Environment.CurrentManagedThreadId))
        {
            ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
            ShowThumbnail = (panel, window, bounds) =>
            {
                calls++;
                card = panel != 0 && window == 1 && bounds.Left > 0 && bounds.Top > 0 && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
                return true;
            },
        };
        host.Prepare(true);
        var item = new WindowItem(1, 1, "Test", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 };
        model.Windows = [item, item with { ThreadId = 0 }, item with { ProcessId = Second }, item with { ProcessStartTime = 0 }];
        model.State.Open(ShellPage.Windows);
        _ = UpdateWindow(host.Panel);
        var trace = new List<string> { calls.ToString(), card.ToString() };
        model.State.Select(1);
        model.State.Select(Second);
        model.State.Select(MissingTime);
        model.Rows.Add(new("Invalid", "window", "1"));
        model.State.Select(MissingWindow);
        trace.Add((calls == 1).ToString());
        provider.Accepted = false;
        model.State.Select(0);
        trace.Add((calls == 1).ToString());
        provider.Accepted = true;
        model.State.Select(1);
        model.State.Select(0);
        trace.Add((calls == Second).ToString());
        _ = SendMessage(host.Bar, SessionChange, SessionLock, 0);
        trace.Add((!model.State.IsOpen).ToString());
        trace.Add((!model.History.IsSessionAvailable).ToString());
        model.State.Open(ShellPage.Windows);
        trace.Add((calls == Second).ToString());
        return trace;
    }
}
