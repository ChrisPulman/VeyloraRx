// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises Windows and file shortcuts on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Reports a failed shortcut without reopening the launcher over Windows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FailedHandoffKeepsWindowsVisible()
    {
        var trace = await SessionTrace(CheckFailedHandoff);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks that preview is passive and activation hands off to Windows.</summary>
    /// <param name="shortcut">The requested Windows shortcut.</param>
    /// <param name="id">The control that receives the activation.</param>
    /// <param name="badge">The displayed keyboard shortcut.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("Win+Ctrl+Shift+0", "taskbar-admin-10", "Win + Ctrl + Shift + 0")]
    [Arguments("Win+D", "show-desktop", "Win + D")]
    [Arguments("Win+M", "minimize-all", "Win + M")]
    [Arguments("Win+Shift+M", "restore-minimized", "Win + Shift + M")]
    [Arguments("Win+E", "file-explorer", "Win + E")]
    public async Task PreviewWindowsAction(string shortcut, string id, string badge)
    {
        var trace = await SessionTrace(() =>
        {
            using var fixture = new RoutingFixture();
            _ = fixture.Host.ProcessRequest(new(1, "preview", WorkerAccess, [shortcut]));
            var row = fixture.Model.Rows[0];
            var passive = fixture.Controls.Count == 0;
            fixture.Invoke(row);
            return [passive.ToString(), row.Verb, row.Target, WindowsShortcuts.Badge(row), fixture.Controls[0], (IsWindowVisible(fixture.Host.ResumeWindow) != 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo($"True|native|{id}|{badge}|{id}|True");
    }

    /// <summary>Checks unassigned chords, repeats and native editing without executing a transfer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProtectedTransferGestures()
    {
        var trace = await SessionTrace(CheckTransferGestures);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Injects a modifier rejection after the host releases ownership.</summary>
    /// <returns>Observed latch, focus and notification state.</returns>
    private static List<string> CheckFailedHandoff()
    {
        const string Blocked = "Release the modifier";
        using var fixture = new RoutingFixture { ControlFailure = new InvalidOperationException(Blocked) };
        fixture.Invoke(new("Focus Windows taskbar apps", ShellModel.NativeVerb, "taskbar-focus"));
        var host = fixture.Host;
        return
        [
            (!fixture.Model.State.IsOpen).ToString(),
            (IsWindowVisible(host.ResumeWindow) != 0).ToString(),
            (GetForegroundWindow() != host.ResumeWindow).ToString(),
            (fixture.Model.Alerts[^1] == Blocked).ToString(),
        ];
    }

    /// <summary>Exercises the actual browser list and search box using the test keyboard state.</summary>
    /// <returns>Observed command routing.</returns>
    private static List<string> CheckTransferGestures()
    {
        const int Repeat = 1 << 30;
        const uint SelectedCount = 0x190;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'A' };
        var before = SendMessage(list, SelectedCount, 0, 0);
        var trace = new List<string>();
        fixture.ControlDown = true;
        fixture.WindowsDown = true;
        trace.Add((!browser.Key(key)).ToString());
        trace.Add((!browser.Key(key with { Word = 'X' })).ToString());
        fixture.WindowsDown = false;
        fixture.ShiftDown = true;
        trace.Add((!browser.Key(key with { Word = 'X' })).ToString());
        fixture.ShiftDown = false;
        trace.Add(browser.Key(key with { Data = Repeat }).ToString());
        trace.Add(browser.Key(key with { Word = 'X', Data = Repeat }).ToString());
        trace.Add((!browser.Key(key with { Window = GetDlgItem(browser.Window, BrowserSearch) })).ToString());
        trace.Add((SendMessage(list, SelectedCount, 0, 0) == before).ToString());
        return trace;
    }
}
