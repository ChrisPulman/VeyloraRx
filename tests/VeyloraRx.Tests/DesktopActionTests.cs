// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises safe actions using controls on an unactivated private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Control notification used to activate the selected row.</summary>
    private const uint ActivateRow = 0x200C9;

    /// <summary>Native command message.</summary>
    private const uint CommandMessage = 0x111;

    /// <summary>Native list selection message.</summary>
    private const uint SelectRowMessage = 0x186;

    /// <summary>The panel list control identifier.</summary>
    private const int ResultsControl = 201;

    /// <summary>Private host window class.</summary>
    private const string HostClass = "Static";

    /// <summary>Private host window title.</summary>
    private const string HostTitle = "VeyloraRx Desktop";

    /// <summary>Theme selected by the fixture.</summary>
    private const string LightTheme = "Light";

    /// <summary>Verifies preferences, task transitions, rejected rows and deletion without system actions.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsolatedActions()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseActions)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        string[] expected =
        [
            "top", "bottom", TrueText, FalseText, LightTheme, LightTheme, "Help", ">", "Calendar", TrueText, TrueText, TrueText, "Plans", "1", nameof(ShellPage.Notifications), TrueText, "1",
            TrueText, TrueText, FalseText, FalseText, "0", "0", "0", nameof(ShellPage.Notifications), "1", nameof(ShellPage.Notifications),
            "2", "Calendar", "revealed", "alongside", "resume", "unsupported", "unsupported", TrueText, FalseText,
        ];
        await Assert.That(string.Join('|', trace)).IsEqualTo(string.Join('|', expected));
    }

    /// <summary>Builds a host whose recovery platform cannot alter Explorer.</summary>
    /// <returns>The observable outcomes.</returns>
    private static List<string> ExerciseActions()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-actions-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            var platform = new NoTakeover();
            using var recovery = new RecoverySession(platform);
            using var host = new Desktop(model, recovery);
            host.Prepare(true);
            var trace = new List<string>();
            TracePreferences(host, model, trace);
            TraceTasks(host, model, trace);
            TraceDeletion(host, model, trace, root.FullName);
            TraceRejectedRows(host, model, trace, root.FullName);
            TraceSessionMessages(host, model, trace);
            trace.Add(platform.Attempted.ToString());
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Invokes only rows whose actions remain within the isolated host.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="row">The explicitly approved row.</param>
    private static void InvokeIsolatedRow(Desktop host, ShellModel model, in Tile row)
    {
        _ = Call(host, "apps");
        var list = GetDlgItem(GetParent(GetFocus()), ResultsControl);
        model.Rows.Clear();
        model.Rows.Add(row);
        model.State.Select(0);
        _ = SendMessage(list, SelectRowMessage, 0, 0);
        _ = SendMessage(FindWindow(HostClass, HostTitle), CommandMessage, ActivateRow, 0);
    }

    /// <summary>Exercises both dock edges, history consent, theme reload and navigation rows.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="trace">The outcomes.</param>
    private static void TracePreferences(Desktop host, ShellModel model, List<string> trace)
    {
        const string Edge = "edge";
        const string History = "history";
        InvokeIsolatedRow(host, model, new(string.Empty, Edge, string.Empty));
        trace.Add(model.Settings.DockEdge);
        InvokeIsolatedRow(host, model, new(string.Empty, Edge, string.Empty));
        trace.Add(model.Settings.DockEdge);
        InvokeIsolatedRow(host, model, new(string.Empty, History, string.Empty));
        trace.Add(model.Settings.ClipboardHistory.ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, History, string.Empty));
        trace.Add(model.Settings.ClipboardHistory.ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, ThemeText, LightTheme));
        trace.Add(model.Settings.Theme);
        InvokeIsolatedRow(host, model, new(string.Empty, "reload", string.Empty));
        trace.Add(model.Settings.Theme);
        InvokeIsolatedRow(host, model, new(string.Empty, "open", "Help"));
        trace.Add(model.State.Page.ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, "prefix", ">"));
        trace.Add(model.State.Query);
        TraceCalendarInput(host, model, trace);
    }

    /// <summary>Exercises the real calendar list and input without saving an appointment.</summary>
    /// <param name="host">The private desktop.</param>
    /// <param name="model">The shell state.</param>
    /// <param name="trace">Observed transitions.</param>
    private static void TraceCalendarInput(Desktop host, ShellModel model, List<string> trace)
    {
        _ = Call(host, "calendar");
        var edit = GetFocus();
        var list = GetDlgItem(GetParent(edit), ResultsControl);
        var bar = FindWindow(HostClass, HostTitle);
        var today = model.Rows[1].Target;
        _ = SendMessage(list, SelectRowMessage, 1, 0);
        _ = SendMessage(bar, CommandMessage, ActivateRow, 0);
        trace.Add(model.State.Page.ToString());
        trace.Add((model.State.Query == today).ToString());
        _ = SetWindowText(edit, "+ review tomorrow 12:00 tz:eastern stan");
        var index = model.Rows.FindIndex(static row => row.Target == "Eastern Standard Time");
        _ = SendMessage(list, SelectRowMessage, (nuint)index, 0);
        _ = SendMessage(bar, CommandMessage, ActivateRow, 0);
        trace.Add((model.State.Query == "+ review tomorrow 12:00 tz:Eastern Standard Time").ToString());
        trace.Add((GetFocus() == edit && model.Plans.Rows.Count == 0).ToString());
    }

    /// <summary>Exercises task creation, rejection, completion and completed timer restart.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="trace">The outcomes.</param>
    private static void TraceTasks(Desktop host, ShellModel model, List<string> trace)
    {
        const string Plan = "plan";
        const string TaskAction = "task";
        InvokeIsolatedRow(host, model, new(string.Empty, Plan, "+ Isolated task"));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Plans.Rows.Count.ToString(CultureInfo.InvariantCulture));
        InvokeIsolatedRow(host, model, new(string.Empty, Plan, "+ travel tomorrow 09:00 tz:Missing zone"));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Alerts[0].Contains("Windows time zone", StringComparison.Ordinal).ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, "dismiss", "0"));
        trace.Add(model.Plans.Rows.Count.ToString(CultureInfo.InvariantCulture));
        InvokeIsolatedRow(host, model, new(string.Empty, TaskAction, model.Plans.Rows[0].Id.ToString("D")));
        trace.Add(model.Plans.Rows[0].IsCompleted.ToString());
        _ = model.Plans.Execute("timer 1 Isolated countdown");
        var timer = model.Plans.Rows[1].Id;
        InvokeIsolatedRow(host, model, new(string.Empty, TaskAction, timer.ToString("D")));
        trace.Add(model.Plans.Rows[1].IsPaused.ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, TaskAction, timer.ToString("D")));
        trace.Add(model.Plans.Rows[1].IsPaused.ToString());
        model.Plans.Complete(timer);
        InvokeIsolatedRow(host, model, new(string.Empty, TaskAction, timer.ToString("D")));
        trace.Add(model.Plans.Rows[1].IsCompleted.ToString());
        InvokeIsolatedRow(host, model, new(string.Empty, TaskAction, Guid.NewGuid().ToString("D")));
        model.AddAlert("Isolated notification");
        InvokeIsolatedRow(host, model, new(string.Empty, "dismiss", "0"));
        trace.Add(model.Alerts.Count.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Deletes private fixture data through the native keyboard message pump.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="trace">The outcomes.</param>
    /// <param name="root">Fixture directory.</param>
    private static void TraceDeletion(Desktop host, ShellModel model, List<string> trace, string root)
    {
        _ = model.Shelf.Add(Path.Combine(root, "shelf.txt"));
        DeleteSelected(host, model, ShellPage.Shelf);
        trace.Add(model.Shelf.Items.Count.ToString(CultureInfo.InvariantCulture));
        model.TogglePin(Path.Combine(root, "pin.exe"));
        DeleteSelected(host, model, ShellPage.Pins);
        trace.Add(model.Settings.Pins.Length.ToString(CultureInfo.InvariantCulture));
        DeleteSelected(host, model, ShellPage.Plans);
        DeleteSelected(host, model, ShellPage.Plans);
        _ = Call(host, "apps");
        model.State.Select(int.MaxValue);
        model.Rows.Clear();
        _ = SendMessage(FindWindow(HostClass, HostTitle), CommandMessage, ActivateRow, 0);
    }

    /// <summary>Runs a delete key against the list and consumes the pump exit before returning.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="page">The page containing fixture data.</param>
    private static void DeleteSelected(Desktop host, ShellModel model, ShellPage page)
    {
        const uint Key = 0x100;
        const int Delete = 46;
        const uint Close = 0x10;
        _ = Call(host, "apps");
        model.State.Open(page);
        var list = GetDlgItem(GetParent(GetFocus()), ResultsControl);
        _ = SetFocus(list);
        _ = PostMessage(list, Key, Delete, 0);
        if (page == ShellPage.Plans && model.Rows.Count != 0)
        {
            const int Enter = 13;
            _ = PostMessage(list, Key, Enter, 0);
        }

        _ = PostMessage(FindWindow(HostClass, HostTitle), Close, 0, 0);
        _ = host.Pump();
    }

    /// <summary>Uses malformed and missing targets that cannot launch or alter another application.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="trace">The outcomes.</param>
    /// <param name="root">Fixture directory.</param>
    private static void TraceRejectedRows(Desktop host, ShellModel model, List<string> trace, string root)
    {
        InvokeIsolatedRow(host, model, new(string.Empty, "open", "invalid-page"));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Alerts.Count.ToString(CultureInfo.InvariantCulture));
        InvokeIsolatedRow(host, model, new(string.Empty, "launch", Path.Combine(root, "missing.exe")));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Alerts.Count.ToString(CultureInfo.InvariantCulture));
        InvokeIsolatedRow(host, model, new(string.Empty, "launch", "relative-target"));
        InvokeIsolatedRow(host, model, new(string.Empty, "window", "0"));
        InvokeIsolatedRow(host, model, new(string.Empty, "none", string.Empty));
    }

    /// <summary>Sends only non-destructive session notifications to private host windows.</summary>
    /// <param name="host">The host.</param>
    /// <param name="model">The model.</param>
    /// <param name="trace">The outcomes.</param>
    private static void TraceSessionMessages(Desktop host, ShellModel model, List<string> trace)
    {
        const int StatusButton = 103;
        const int RevealButton = 100;
        const int ResumeButton = 101;
        const uint Tick = 0x113;
        const uint ClipboardUpdate = 0x31D;
        const uint DisplayChange = 0x7E;
        const uint WindowChange = 0x8004;
        const uint Drain = 0x8005;
        const uint AppBar = 0x8003;
        const int Oversize = 1025;
        var bar = FindWindow(HostClass, HostTitle);
        _ = SendMessage(bar, CommandMessage, StatusButton, 0);
        trace.Add(model.State.Page.ToString());
        _ = SendMessage(bar, CommandMessage, RevealButton, 0);
        _ = SendMessage(bar, Tick, 1, 0);
        _ = SendMessage(bar, ClipboardUpdate, 0, 0);
        trace.Add(Call(host, "status"));
        _ = SendMessage(bar, CommandMessage, ResumeButton, 0);
        _ = SendMessage(bar, ClipboardUpdate, 0, 0);
        trace.Add(Call(host, "status"));
        trace.Add(Call(host, "resume"));
        trace.Add(Call(host, TimerText, "0", "Rejected"));
        trace.Add(Call(host, NotifyText, new string('x', Oversize)));
        trace.Add(Call(host, "keys").Contains("Search", StringComparison.Ordinal).ToString());
        _ = SendMessage(bar, DisplayChange, 0, 0);
        _ = SendMessage(bar, WindowChange, 0, 0);
        _ = SendMessage(bar, Drain, 0, 0);
        _ = SendMessage(bar, AppBar, 0, 0);
        _ = SendMessage(FindWindow(HostClass, "VeyloraRx Dock"), AppBar, 0, 0);
    }
}
