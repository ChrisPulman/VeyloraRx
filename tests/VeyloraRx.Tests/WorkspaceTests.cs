// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Globalization;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises per-workspace ownership without sending system key events.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Bar notification for a coalesced set of window changes.</summary>
    private const uint ForegroundEvent = 0x8004;

    /// <summary>Exercises the real appbar message handlers using fake monitor and workspace providers.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task DisplayAndWorkspaceTransitions()
    {
        var trace = await SessionTrace(FollowWorkspace);
        await Assert.That(trace).IsEqualTo("True|6|True|True|True|True|True|True|0");
    }

    /// <summary>Verifies idempotent cleanup and invalid startup inputs.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task LifecycleBoundaries()
    {
        using var factory = new SessionOptions().OpenRecovery();
        await Assert.That(factory.IsGuardAlive).IsFalse();
        const int BadArgs = 2;
        await Assert.That(Program.Guard(["--guard", "0", "0", "0", "invalid"])).IsEqualTo(BadArgs);
        await Assert.That(Desktop.PumpStatus(-1, 0)).IsEqualTo(1);
        await Assert.That(Palette.IsDark(null)).IsFalse();
        await Assert.That(Palette.IsDark(1)).IsFalse();
        await Assert.That(Palette.IsDark(0)).IsTrue();
        const int Dpi = 96;
        var palette = new Palette(LightTheme, Dpi);
        palette.Dispose();
        palette.Dispose();
        var strip = new DisplayStrip(new(0), new(0), FixtureScreens().Primary, LightTheme);
        strip.Dispose();
        strip.Dispose();
        var trace = await SessionTrace(ColdHost);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Verifies that invalid creation requests fail before resources are exposed.</summary>
    /// <returns>Resource and failure observations.</returns>
    private static List<string> ColdHost()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery);
        var trace = new List<string> { (host.Bar == 0 && host.Panel == 0 && host.ResumeWindow == 0).ToString() };
        const int MissingOwner = -2;
        Action[] requests =
        [
            () =>
            {
                using var window = new OwnedWindow(host.Surface("Missing owner", true, MissingOwner));
            },
            () => host.Child(0, 1, "Invalid", "VeyloraRx.NotRegistered"),
        ];
        foreach (var request in requests)
        {
            try
            {
                request();
            }
            catch (Win32Exception)
            {
                trace.Add(TrueText);
            }
        }

        CheckNarrowLayout(model, recovery);
        return trace;
    }

    /// <summary>Handles nested layout changes on a narrow monitor with no preview card.</summary>
    /// <param name="model">Temporary model.</param>
    /// <param name="recovery">Isolated recovery.</param>
    private static void CheckNarrowLayout(ShellModel model, RecoverySession recovery)
    {
        const int Narrow = 480;
        const int Height = 640;
        const int Dpi = 96;
        var area = new VeyloraRx.Layout.DisplayBounds(0, 0, Narrow, Height);
        nint bar = 0;
        VeyloraRx.Layout.DisplayMonitor[] ReadScreens()
        {
            if (bar != 0)
            {
                _ = SendMessage(bar, ApplyLayout, 0, 0);
            }

            return [new(1, "Small display", area, area, Dpi, true)];
        }

        using var desktop = new Desktop(model, recovery) { EnumerateDisplays = ReadScreens };
        desktop.Prepare(true);
        bar = desktop.Bar;
        _ = SendMessage(bar, ApplyLayout, 0, 0);
        _ = Call(desktop, "apps");
        _ = InvalidateRect(bar, 0, 1);
        _ = UpdateWindow(bar);
        _ = Call(desktop, RevealCommand);
        _ = InvalidateRect(desktop.ResumeWindow, 0, 1);
        _ = UpdateWindow(desktop.ResumeWindow);
    }

    /// <summary>Changes the foreground target, workspace, monitor and selected surface in sequence.</summary>
    /// <returns>Position, visibility and command observations.</returns>
    private static List<string> FollowWorkspace()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var desktops = new WorkspaceProbe();
        var (primary, secondary) = FixtureScreens();
        nint foreground = 0;
        using var host = new Desktop(model, recovery, desktops: new(desktops, Environment.CurrentManagedThreadId))
        {
            EnumerateDisplays = () => [primary, secondary],
            Foreground = () => foreground,
            MonitorForWindow = _ => (nint)secondary.Handle,
            ReadMetrics = static () => throw new Win32Exception(),
        };
        host.Prepare(true);
        var trace = new List<string>();
        var bar = host.Bar;
        foreach (var surface in new[] { host.Panel, host.ResumeWindow, bar })
        {
            foreground = surface;
            _ = SendMessage(bar, ForegroundEvent, 0, 0);
        }

        trace.Add((desktops.Moved.Count == 0).ToString());
        foreground = (nint)secondary.Handle;
        _ = SendMessage(bar, ForegroundEvent, 0, 0);
        trace.Add(desktops.Moved.Count.ToString(CultureInfo.InvariantCulture));
        desktops.Current = true;
        CheckDockButtons(host, model, trace);
        _ = Call(host, "displays", "Active");
        _ = SendMessage(bar, ForegroundEvent, 0, 0);
        _ = SendMessage(bar, ForegroundEvent, 0, 0);
        _ = GetWindowRect(bar, out var position);
        trace.Add((position.Left == secondary.WorkArea.Left).ToString());
        CheckPanelButtons(host, model, trace, desktops);
        return trace;
    }

    /// <summary>Ensures each physical dock receives its own tasks and retires stale ones.</summary>
    /// <param name="host">Private desktop.</param>
    /// <param name="model">Window model.</param>
    /// <param name="trace">Observations.</param>
    private static void CheckDockButtons(Desktop host, ShellModel model, List<string> trace)
    {
        const int Slot = 300;
        const uint Popup = 0x80000000;
        using var fixture = new OwnedWindow(CreateWindowEx(0, HostClass, "Workspace fixture", Popup, 0, 0, 1, 1, 0, 0, 0, 0));
        model.Windows = [new(fixture.Window, (uint)Environment.ProcessId, "Window", string.Empty, string.Empty, false, true)];
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        var button = GetDlgItem(dock, Slot);
        _ = UpdateWindow(dock);
        _ = UpdateWindow(button);
        var visible = IsWindowVisible(button);
        _ = SendMessage(host.Bar, ForegroundEvent, 0, 0);
        trace.Add((visible != 0 && IsWindowVisible(button) == 0).ToString());
    }

    /// <summary>Activates the title controls and explicit recovery actions on the private desktop.</summary>
    /// <param name="host">Isolated desktop.</param>
    /// <param name="model">Session state.</param>
    /// <param name="trace">Observed actions.</param>
    /// <param name="desktops">Task View requests.</param>
    private static void CheckPanelButtons(Desktop host, ShellModel model, List<string> trace, WorkspaceProbe desktops)
    {
        const int ClosePanel = 105;
        const int Action = 106;
        const int Quit = 102;
        _ = SendMessage(host.Panel, CommandMessage, Desktop.DisplayButton, 0);
        trace.Add((model.State.Page == ShellPage.Layouts).ToString());
        _ = SendMessage(host.Panel, CommandMessage, ClosePanel, 0);
        trace.Add((!model.State.IsOpen).ToString());
        _ = SendMessage(host.Bar, CommandMessage, Desktop.DesktopsButton, 0);
        trace.Add(desktops.Overview.ToString());
        _ = Call(host, "search");
        _ = SendMessage(host.Panel, CommandMessage, Action, 0);
        _ = UpdateWindow(host.ResumeWindow);
        trace.Add((IsWindowVisible(host.ResumeWindow) != 0).ToString());
        _ = SendMessage(host.Bar, ForegroundEvent, 0, 0);
        _ = SendMessage(host.ResumeWindow, CommandMessage, Quit, 0);
        trace.Add(host.Pump().ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Observes workspace changes without moving user windows.</summary>
    private sealed class WorkspaceProbe : IVirtualDesktopPlatform
    {
        /// <summary>Gets each unique moved surface.</summary>
        internal HashSet<nint> Moved { get; } = [];

        /// <summary>Gets or sets a value indicating whether the bar is already current.</summary>
        internal bool Current { get; set; }

        /// <summary>Gets a value indicating whether Task View was requested.</summary>
        internal bool Overview { get; private set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsKnownCurrent(nint window) => IsCurrent(window);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsCurrent(nint window) => Current;

        /// <inheritdoc/>
        public bool SendShortcut(DesktopShortcut shortcut) => Overview = shortcut == DesktopShortcut.TaskView;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Follow(nint shellWindow, nint foreground) => Moved.Add(shellWindow);

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
