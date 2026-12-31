// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises keyboard, pointer and stale target handling in the native picker.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks the picker always uses the originally selected window.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SnapPickerPlacement()
    {
        var trace = await SessionTrace(ExerciseSnap);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Exercises the empty state independently of the window catalogue.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task EmptySnapPicker()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        model.State.Open(ShellPage.Snap);
        model.Project();
        await Assert.That(model.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Applies a third to an isolated negative-coordinate monitor and then restores it.</summary>
    /// <returns>Placement and navigation observations.</returns>
    private static List<string> ExerciseSnap()
    {
        const int Choices = 10;
        const int Third = 400;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var windows = new PlacementProbe();
        using var layouts = new WindowLayouts(windows, Environment.CurrentManagedThreadId);
        using var host = new Desktop(model, recovery, arrangements: layouts) { KeyState = key => key == 0x11 && model.State.Page != ShellPage.Snap ? (short)-1 : (short)0 };
        host.Prepare(true);
        var app = new WindowItem(1, 1, "Text editor", string.Empty, string.Empty, false, true) { ThreadId = 1, ProcessStartTime = 1 };
        model.Windows = [app];
        model.State.Open(ShellPage.Windows);
        var trace = new List<string> { SnapKeyPress(host, 'S').ToString() };
        trace.Add((model.State.Page == ShellPage.Snap && model.Rows.Count == Choices).ToString());
        foreach (var row in model.Rows)
        {
            model.State.Select(model.Rows.IndexOf(row));
            _ = UpdateWindow(host.Panel);
        }

        trace.Add((model.Rows[0].Target == app.Title && TileText.Icon(model.Rows[0]) == TileText.Layout).ToString());
        model.Windows = [];
        model.State.SetQuery("centre");
        trace.Add((model.Rows.Count == 1 && model.Rows[0].Window == app).ToString());
        host.AcceptSelection(0);
        trace.Add((!model.State.IsOpen && model.SnapTarget is null).ToString());
        trace.Add((windows.Area.Left == -(Third + Third) && windows.Area.Right == -Third).ToString());
        trace.Add((layouts.Undo() == 1 && windows.Restored == 1).ToString());
        ProbeSnapNavigation(host, model, app, trace);
        return trace;
    }

    /// <summary>Checks click, Escape, incomplete rows and failed placement.</summary>
    /// <param name="host">Private desktop.</param>
    /// <param name="model">Session data.</param>
    /// <param name="app">Window snapshot.</param>
    /// <param name="trace">Test observations.</param>
    private static void ProbeSnapNavigation(Desktop host, ShellModel model, WindowItem app, List<string> trace)
    {
        const int Escape = 27;
        model.Windows = [app with { ThreadId = 0 }];
        model.State.Open(ShellPage.Windows);
        _ = SendMessage(host.Panel, CommandMessage, Desktop.DisplayButton, 0);
        trace.Add((model.State.Page == ShellPage.Snap).ToString());
        model.State.SetQuery("left");
        _ = SnapKeyPress(host, Escape);
        trace.Add((model.State.Page == ShellPage.Snap && model.State.Query.Length == 0).ToString());
        _ = SnapKeyPress(host, Escape);
        trace.Add((model.State.Page == ShellPage.Windows).ToString());
        _ = SendMessage(host.Panel, CommandMessage, Desktop.DisplayButton, 0);
        host.AcceptSelection(0);
        trace.Add((model.State.Page == ShellPage.Notifications && model.Alerts.Count != 0).ToString());
        model.Rows.Clear();
        model.Rows.Add(new("Missing", "window", "1"));
        trace.Add((!SnapKeyPress(host, 'S')).ToString());
    }

    /// <summary>Routes a key to the actual input field.</summary>
    /// <param name="host">Private desktop.</param>
    /// <param name="key">Virtual key.</param>
    /// <returns>Whether the key was consumed.</returns>
    private static bool SnapKeyPress(Desktop host, int key)
    {
        const int Input = 200;
        const int KeyDown = 0x100;
        var message = new NativeMessage { Window = GetDlgItem(host.Panel, Input), Word = (nuint)key, Message = KeyDown };
        return host.RouteKey(in message, out _);
    }
}
