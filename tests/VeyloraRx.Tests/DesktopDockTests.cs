// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Tests the private monitor edge and keyboard-driven pin order.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Identifies the window message used to enter the dock target.</summary>
    private const uint PointerMove = 0x200;

    /// <summary>Verifies expansion, pointer departure, overflow and returning to the original size.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AutomaticDock()
    {
        var trace = await SessionTrace(CheckDock);
        await Assert.That(trace).IsEqualTo("False|True|True|True|True|True|True|True|True|True|Search");
    }

    /// <summary>Verifies that pin order is persisted and boundary gestures are harmless.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PinOrdering()
    {
        var trace = await SessionTrace(CheckPinOrder);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks both pointer commands in filtered and full lists and after navigation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PointerOrdering()
    {
        var trace = await SessionTrace(CheckPinActions);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Moves a pin without launching it or applying old button messages on another page.</summary>
    /// <returns>Private desktop observations.</returns>
    private static List<string> CheckPinActions()
    {
        const int Narrow = 244;
        using var root = new SessionRoot();
        using var recovery = new Recovery.RecoverySession(new NoTakeover());
        using var model = new ShellModel(root.Path, root.Path);
        var screen = FixtureScreens().Primary;
        using var host = new Desktop(model, recovery) { EnumerateDisplays = () => [screen] };
        host.Prepare(true);
        var first = Path.Combine(root.Path, "First.exe");
        var second = Path.Combine(root.Path, "Second.exe");
        model.Save(model.Settings with { Pins = [first] });
        model.State.Open(ShellPage.Pins);
        var trace = new List<string> { (GetDlgItem(host.Panel, Desktop.PinEarlierButton) == 0).ToString() };
        model.Save(model.Settings with { Pins = [first, second] });
        model.State.SetQuery("First");
        var up = GetDlgItem(host.Panel, Desktop.PinEarlierButton);
        var down = GetDlgItem(host.Panel, Desktop.PinLaterButton);
        trace.Add((IsWindowVisible(up) != 0 && IsWindowVisible(down) != 0).ToString());
        _ = UpdateWindow(up);
        _ = UpdateWindow(down);
        _ = SendMessage(host.Panel, CommandMessage, Desktop.PinLaterButton, 0);
        trace.Add((model.Settings.Pins[1] == first && model.State.SelectedIndex == 1).ToString());
        _ = SendMessage(host.Panel, CommandMessage, Desktop.PinEarlierButton, 0);
        model.Reload();
        trace.Add((model.Settings.Pins[0] == first).ToString());
        model.State.SetQuery("no-match");
        _ = SendMessage(host.Panel, CommandMessage, Desktop.PinLaterButton, 0);
        trace.Add((model.Settings.Pins[0] == first).ToString());
        model.State.SetQuery(string.Empty);
        screen = screen with { Bounds = screen.Bounds with { Right = Narrow }, WorkArea = screen.WorkArea with { Right = Narrow } };
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        trace.Add((IsWindowVisible(up) == 0).ToString());
        model.State.Open(ShellPage.Access);
        _ = SendMessage(host.Panel, CommandMessage, Desktop.PinLaterButton, 0);
        trace.Add((IsWindowVisible(down) == 0).ToString());
        trace.Add((model.Settings.Pins[0] == first).ToString());
        return trace;
    }

    /// <summary>Exercises an auto-hidden footer with a bounded artificial window list.</summary>
    /// <returns>Observed edge sizes, overflow caption and command results.</returns>
    private static List<string> CheckDock()
    {
        const string AutoHide = "autohide";
        const int Edge = 3;
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        var full = DockHeight(dock);
        _ = SendMessage(dock, PointerMove, 0, 0);
        fixture.Invoke(new(string.Empty, "reserve", string.Empty));
        var trace = new List<string> { model.Settings.DockReserve.ToString() };
        fixture.Invoke(new(string.Empty, AutoHide, string.Empty));
        _ = SendMessage(fixture.Bar, PointerMove, 0, 0);
        _ = SendMessage(fixture.Host.Panel, PointerMove, 0, 0);
        _ = SendMessage(fixture.Bar, HealthTick, 0, 0);
        trace.Add((DockHeight(dock) == Edge).ToString());
        _ = SendMessage(dock, PointerMove, 0, 0);
        _ = SendMessage(fixture.Bar, HealthTick, 0, 0);
        trace.Add((DockHeight(dock) == full).ToString());
        ExercisePointer(fixture, dock, trace);
        fixture.Invoke(new(string.Empty, AutoHide, string.Empty));
        trace.Add((DockHeight(dock) == full).ToString());
        var windows = new WindowItem[DisplayStrip.Capacity + 1];
        for (var i = 0; i < windows.Length; i++)
        {
            windows[i] = new(i + 1, 1, "Example window", string.Empty, string.Empty, false, false);
        }

        model.Windows = windows;
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        trace.Add(DockLabel(dock).StartsWith("More", StringComparison.Ordinal).ToString());
        model.Windows = [];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        trace.Add((DockLabel(dock) == "Windows").ToString());
        fixture.Invoke(new(string.Empty, "rescan", string.Empty));
        trace.Add(model.State.Page.ToString());
        return trace;
    }

    /// <summary>Tests all four edges of the dock without moving the system pointer.</summary>
    /// <param name="fixture">The isolated desktop.</param>
    /// <param name="dock">The dock under test.</param>
    /// <param name="trace">Recorded observations.</param>
    private static void ExercisePointer(RoutingFixture fixture, nint dock, List<string> trace)
    {
        const int WordBits = 32;
        _ = GetWindowRect(dock, out var expanded);
        fixture.Cursor = (long)expanded.Top << WordBits;
        _ = SendMessage(fixture.Bar, HealthTick, 0, 0);
        foreach (var point in new[] { fixture.Cursor.Value | uint.MaxValue, fixture.Cursor.Value | (uint)expanded.Right, 0, (long)expanded.Bottom << WordBits })
        {
            fixture.Cursor = point;
            _ = SendMessage(fixture.Bar, HealthTick, 0, 0);
            trace.Add((DockHeight(dock) < expanded.Bottom - expanded.Top).ToString());
            _ = SendMessage(dock, PointerMove, 0, 0);
        }
    }

    /// <summary>Reads the dock height without activating it.</summary>
    /// <param name="dock">The target footer.</param>
    /// <returns>Its height in device pixels.</returns>
    private static int DockHeight(nint dock)
    {
        _ = GetWindowRect(dock, out var bounds);
        return bounds.Bottom - bounds.Top;
    }

    /// <summary>Reads the accessible window picker caption.</summary>
    /// <param name="dock">The target footer.</param>
    /// <returns>The picker caption.</returns>
    private static unsafe string DockLabel(nint dock)
    {
        const int Capacity = 64;
        char* buffer = stackalloc char[Capacity];
        var length = GetWindowText(GetDlgItem(dock, (int)ShellPage.Windows), buffer, Capacity);
        return new(buffer, 0, length);
    }

    /// <summary>Exercises the native input route on the Pins page.</summary>
    /// <returns>The observed application order.</returns>
    private static List<string> CheckPinOrder()
    {
        const uint Up = 0x26;
        const uint Down = 0x28;
        using var fixture = new RoutingFixture { ControlPressed = true };
        var model = fixture.Model;
        var first = Path.Combine(fixture.Root.FullName, "Alpha.exe");
        var second = Path.Combine(fixture.Root.FullName, "Beta.exe");
        model.Save(model.Settings with { Pins = [first, second] });
        _ = Call(fixture.Host, "dock");
        DeliverPinKey(fixture, Up);
        var trace = new List<string> { (model.Settings.Pins[0] == first).ToString() };
        DeliverPinKey(fixture, Down);
        DeliverPinKey(fixture, Down);
        trace.Add((model.Settings.Pins[1] == first).ToString());
        DeliverPinKey(fixture, Up);
        model.Reload();
        trace.Add((model.Settings.Pins[0] == first).ToString());
        fixture.ControlPressed = false;
        DeliverPinKey(fixture, Down);
        fixture.ControlPressed = true;
        model.Rows[1] = new("Stale", RoutingLaunchVerb, "unavailable");
        DeliverPinKey(fixture, Up);
        model.Rows.Clear();
        DeliverPinKey(fixture, Down);
        DeliverPinKey(fixture, 0x41);
        trace.Add((model.Settings.Pins[0] == first).ToString());
        return trace;
    }

    /// <summary>Posts a key followed by a private message loop exit.</summary>
    /// <param name="fixture">The isolated desktop.</param>
    /// <param name="key">The virtual key.</param>
    private static void DeliverPinKey(RoutingFixture fixture, uint key)
    {
        _ = PostMessage(GetFocus(), 0x100, key, 0);
        _ = PostMessage(fixture.Bar, 0x10, 0, 0);
        _ = fixture.Host.Pump();
    }
}
