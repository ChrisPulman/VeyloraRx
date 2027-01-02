// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises the switcher on an isolated desktop with a recording compositor.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Progress titles update without withdrawing the selected preview or rebuilding unrelated rows.</summary>
    /// <returns>Observed switcher behavior.</returns>
    [Test]
    public async Task ProgressTitleKeepsThumbnail()
    {
        var trace = await SessionTrace(CheckProgressTitles);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Updates two captions and verifies that dismissing the view never closes a source.</summary>
    /// <returns>Presentation observations.</returns>
    private static List<string> CheckProgressTitles()
    {
        using var root = new SessionRoot();
        using var recovery = new RecoverySession(new NoTakeover());
        using var model = new ShellModel(root.Path, root.Path);
        var windows = new RoutingWindows();
        var calls = 0;
        using var host = new Desktop(model, recovery, new WindowCatalog(windows), new VirtualDesktops(new RoutingDesktops(), Environment.CurrentManagedThreadId))
        {
            ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
            ShowThumbnail = (panel, source, bounds) =>
            {
                _ = Interlocked.Increment(ref calls);
                return bounds;
            },
        };
        host.Prepare(true);
        const int Other = 2;
        var item = new WindowItem(1, 1, "7% complete", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 };
        var other = item with { Handle = Other, Title = "Notes" };
        model.Windows = [item, other];
        model.State.Open(ShellPage.Windows);
        AwaitPreview(host);
        var popup = host.VisiblePreview;
        var close = GetDlgItem(host.Panel, Desktop.CloseViewButton);
        var trace = new List<string> { (IsWindowVisible(close) != 0).ToString() };
        host.RefreshWindowRows();
        model.Windows = [item with { Title = "8% complete" }, other with { Title = "Notes edited" }];
        host.RefreshWindowRows();
        trace.Add((host.VisiblePreview == popup && calls == 1).ToString());
        trace.Add((model.Rows[0].Title == "8% complete" && model.Rows[1].Title == "Notes edited").ToString());
        model.Save(model.Settings with { Layout = "Compact" });
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        AwaitPreview(host);
        model.Windows = [other, item];
        host.RefreshWindowRows();
        trace.Add((model.Rows[0].Window == other).ToString());
        model.Rows[0] = default;
        host.RefreshWindowRows();
        model.Windows = [item];
        host.RefreshWindowRows();
        model.ApplicationFilter = item;
        host.RefreshWindowRows();
        model.ApplicationFilter = null;
        model.State.SetQuery("complete");
        host.RefreshWindowRows();
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("@");
        host.RefreshWindowRows();
        trace.Add((IsWindowVisible(close) == 0).ToString());
        model.State.Open(ShellPage.Windows);
        _ = SendMessage(host.Panel, CommandMessage, Desktop.CloseViewButton, 0);
        trace.Add((!model.State.IsOpen && windows.Calls.Count == 0).ToString());
        return trace;
    }
}
