// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;
using Browser = VeyloraRx.Desktop.ExplorerWindow;

namespace VeyloraRx.Tests;

/// <summary>Exercises file drops on inactive explorer tabs.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Copies to the inactive folder and rejects the inactive computer overview without navigating.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserDropsOnInactiveTabs()
    {
        var trace = await SessionTrace(DropOnInactiveTabs);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Delivers native file lists at the visible tab controls on a private desktop.</summary>
    /// <returns>Transfer and navigation observations.</returns>
    private static List<string> DropOnInactiveTabs()
    {
        using var fixture = new FilesFixture();
        var active = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(fixture.Data), "Active")).FullName;
        using var browser = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, browser, 0);
        browser.Activate(FilePart.NewTab);
        WaitBrowser(fixture, browser, 1);
        browser.Activate(FilePart.NewTab);
        browser.Visit(active);
        WaitBrowser(fixture, browser, 0);

        var folderTab = GetDlgItem(browser.Window, (int)FilePart.Tab1);
        var homeTab = GetDlgItem(browser.Window, (int)FilePart.Tab2);
        var folderPoint = TabDropPoint(browser, folderTab);
        var homePoint = TabDropPoint(browser, homeTab);
        var trace = new List<string> { (folderTab != 0 && homeTab != 0 && IsWindowVisible(folderTab) != 0 && IsWindowVisible(homeTab) != 0).ToString() };
        var previous = fixture.Host.FileOperation;
        SendDrop(browser.Window, [fixture.File], folderPoint);
        trace.Add((!ReferenceEquals(previous, fixture.Host.FileOperation)).ToString());
        trace.Add((browser.Directory == active).ToString());
        fixture.Complete();
        var leaf = Path.GetFileName(fixture.File);
        trace.Add((File.Exists(Path.Join(fixture.Child, leaf)) && File.Exists(fixture.File)).ToString());
        trace.Add((!File.Exists(Path.Join(active, leaf))).ToString());

        previous = fixture.Host.FileOperation;
        SendDrop(browser.Window, [fixture.File], homePoint);
        trace.Add(ReferenceEquals(previous, fixture.Host.FileOperation).ToString());
        trace.Add((browser.Directory == active && fixture.Model.Alerts.Count == 0).ToString());
        return trace;
    }

    /// <summary>Maps the center of a tab control into frame client coordinates.</summary>
    /// <param name="browser">Receiving frame.</param>
    /// <param name="tab">Native tab button.</param>
    /// <returns>A packed physical client point.</returns>
    private static long TabDropPoint(Browser browser, nint tab)
    {
        const int Half = 2;
        const int CoordinateBits = 32;
        _ = GetClientRect(tab, out var bounds);
        var point = ((long)(bounds.Bottom / Half) << CoordinateBits) | (uint)(bounds.Right / Half);
        _ = MapWindowPoints(tab, browser.Window, ref point, 1);
        return point;
    }
}
