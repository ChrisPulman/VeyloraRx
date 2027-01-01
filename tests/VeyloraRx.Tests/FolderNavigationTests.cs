// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks folder-only navigation on isolated native file controls.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Shared layout setting for folder navigation tests.</summary>
    private const string NavigationDensity = "Balanced";

    /// <summary>Checks tab order, history isolation and all-or-nothing limits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SelectedFolderTabs()
    {
        var trace = await SessionTrace(CheckSelectedTabs);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks independent windows, modifiers and failure cleanup.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SelectedFolderWindows()
    {
        var trace = await SessionTrace(CheckSelectedWindows);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks compact action snapshots and Shift+Enter.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompactFolderWindows()
    {
        var trace = await SessionTrace(CheckCompactWindows);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Rejects mismatched native counts, invalid paths and mixed file batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FolderSelectionRequiresCompletePaths()
    {
        var view = new FolderView("Locations", new Tile("Invalid", BrowseLocation, "relative"));
        await Assert.That(view.FolderPaths([0], 0)).IsEmpty();
        await Assert.That(view.FolderPaths([1], 1)).IsEmpty();
        await Assert.That(view.FolderPaths([0], 1)).IsEmpty();
    }

    /// <summary>Confirms folder navigation and native handoff remain distinct at narrow and full widths.</summary>
    /// <param name="width">Device pixel width.</param>
    /// <param name="dpi">Monitor scaling.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(420, 96)]
    [Arguments(720, 144)]
    [Arguments(1320, 96)]
    [Arguments(1560, 96)]
    [Arguments(1920, 96)]
    [Arguments(2560, 144)]
    public async Task FolderToolbarFits(int width, int dpi)
    {
        const int Height = 800;
        using var palette = new Palette("Dark", dpi);
        var grid = new PanelGrid(width, Height, palette, ViewMetrics.Resolve(NavigationDensity));
        var layout = new ExplorerLayout(grid, palette, true);
        var edge = 0;
        foreach (var part in new[]
        {
            FilePart.New, FilePart.NewText, FilePart.Zip, FilePart.OpenWith, FilePart.Cut, FilePart.Copy, FilePart.CopyPath, FilePart.Paste, FilePart.Rename, FilePart.Invert,
            FilePart.View, FilePart.Checks, FilePart.FolderTabs, FilePart.FolderWindow, FilePart.Actions, FilePart.Properties, FilePart.Windows, FilePart.Details,
        })
        {
            var bounds = layout[part].Bounds;
            await Assert.That(bounds.Left).IsGreaterThanOrEqualTo(edge);
            await Assert.That(bounds.Right).IsGreaterThan(bounds.Left);
            edge = bounds.Right;
        }

        await Assert.That(edge).IsLessThanOrEqualTo(width);
    }

    /// <summary>Checks physical sidebar targets, virtual controls and refreshed account geometry.</summary>
    /// <returns>Layout assertions.</returns>
    [Test]
    public async Task SidebarDropTargets()
    {
        const int Width = 1280;
        const int Height = 800;
        const int Dpi = 144;
        const int ShiftBits = 32;
        using var palette = new Palette("Dark", Dpi);
        var grid = new PanelGrid(Width, Height, palette, ViewMetrics.Resolve(NavigationDensity));
        var layout = new ExplorerLayout(grid, palette, false);
        var tabs = new ExplorerTabs();
        Tile[] places = [new("Work", BrowseLocation, @"D:\Work"), new("Personal", BrowseLocation, @"C:\Sync")];
        layout.Update(tabs, FolderOrder.Name, false, places, false);
        long Point(FilePart part)
        {
            var bounds = layout[part].Bounds;
            return ((long)bounds.Top << ShiftBits) | (uint)bounds.Left;
        }

        var cloud = Point(FilePart.Cloud2);
        await Assert.That(layout.DropLocation(cloud, tabs, places)).IsEqualTo(places[1].Target);
        await Assert.That(layout.DropLocation(Point(FilePart.Documents), tabs, places)).IsEqualTo(ExplorerLayout.Location(FilePart.Documents));
        foreach (var part in new[] { FilePart.Network, FilePart.Computer, FilePart.RecycleBin, FilePart.Drives, FilePart.NewTab, FilePart.CloseTab })
        {
            await Assert.That(layout.DropLocation(Point(part), tabs, places)).IsEmpty();
        }

        layout.Update(tabs, FolderOrder.Name, false, [], false);
        await Assert.That(layout.DropLocation(cloud, tabs, [])).IsNotEqualTo(places[1].Target);
        await Assert.That(layout.DropLocation(-1, tabs, [])).IsNull();
    }

    /// <summary>Checks the full sidebar at laptop height with four sync accounts.</summary>
    /// <returns>Layout assertions.</returns>
    [Test]
    public async Task ExplorerPlacesFit()
    {
        const int Width = 1280;
        const int Height = 680;
        const int Dpi = 96;
        using var palette = new Palette("Dark", Dpi);
        var grid = new PanelGrid(Width, Height, palette, ViewMetrics.Resolve(NavigationDensity));
        var layout = new ExplorerLayout(grid, palette, false);
        var root = new Tile("Account", BrowseLocation, "root");
        layout.Update(new(), FolderOrder.Name, false, [root, root, root, root], false);
        var edge = layout[FilePart.Drives].Bounds.Bottom;
        foreach (var part in new[] { FilePart.Network, FilePart.RecycleBin, FilePart.Cloud1, FilePart.Cloud4, FilePart.Desktop, FilePart.Videos })
        {
            var bounds = layout[part].Bounds;
            await Assert.That(bounds.Top).IsGreaterThanOrEqualTo(edge);
            await Assert.That(bounds.Bottom).IsGreaterThan(bounds.Top);
            edge = bounds.Bottom;
        }

        await Assert.That(edge).IsLessThanOrEqualTo(layout.Results.Bottom);
    }

    /// <summary>Exercises a real extended list selection and two new tabs.</summary>
    /// <returns>History and selection observations.</returns>
    private static List<string> CheckSelectedTabs()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        var other = Directory.CreateDirectory(Path.Join(fixture.Data, "B folder")).FullName;
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        browser.Activate(FilePart.FolderTabs);
        WaitBrowser(fixture, browser, MovedFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var enter = new NativeMessage { Window = list, Message = 0x100, Word = SubmitKey };
        fixture.WindowsDown = true;
        var reserved = !browser.Key(enter);
        fixture.WindowsDown = false;
        var trace = new List<string> { (reserved && browser.Key(enter with { Data = Repeat })).ToString() };
        fixture.ShiftDown = true;
        trace.Add((!browser.Key(enter) && browser.Directory == fixture.Data).ToString());
        fixture.ShiftDown = false;
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        _ = browser.Key(enter);
        trace.Add((browser.Directory == fixture.Data && fixture.Launches.Count == 0).ToString());
        SelectBrowserRow(browser, 0);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        _ = browser.Key(enter);
        browser.Activate(FilePart.Back);
        trace.Add((browser.Directory == fixture.Child).ToString());
        browser.Activate(FilePart.Tab3);
        trace.Add((browser.Directory == other).ToString());
        browser.Activate(FilePart.Tab1);
        WaitBrowser(fixture, browser, MovedFileCount);
        trace.Add((browser.Directory == fixture.Data).ToString());
        for (var tab = MovedFileCount; tab < ExplorerTabs.TabLimit - 1; tab++)
        {
            browser.Activate(FilePart.NewTab);
        }

        browser.Activate(FilePart.Tab1);
        WaitBrowser(fixture, browser, MovedFileCount);
        SelectBrowserRow(browser, 0);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.FolderTabs, 0);
        browser.Activate(FilePart.Tab8);
        trace.Add((browser.Directory == fixture.Data).ToString());
        SelectBrowserRow(browser, 0);
        browser.Activate(FilePart.FolderTabs);
        trace.Add((browser.Directory == fixture.Child).ToString());
        return trace;
    }

    /// <summary>Verifies snapshot validation and cleanup before and after native window creation.</summary>
    /// <returns>Window observations.</returns>
    private static List<string> CheckSelectedWindows()
    {
        const uint SetCount = 0x1A7;
        using var fixture = new FilesFixture { ShiftDown = true };
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var enter = new NativeMessage { Window = list, Message = 0x100, Word = SubmitKey };
        var trace = new List<string> { browser.Key(enter).ToString() };
        trace.Add((host.Explorers.Count == InitialFileCount && browser.Directory == fixture.Data).ToString());
        foreach (var window in host.Explorers.Values)
        {
            if (window == browser)
            {
                continue;
            }

            trace.Add((window.Directory == fixture.Child).ToString());
            window.Dispose();
        }

        fixture.FailFeed = true;
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.FolderWindow, 0);
        fixture.FeedFailure = new System.ComponentModel.Win32Exception();
        _ = browser.Key(enter);
        trace.Add((host.Explorers.Count == 1 && browser.Directory == fixture.Data).ToString());
        fixture.FailFeed = false;
        _ = SendMessage(list, SetCount, ExplorerTabs.TabLimit + 1, 0);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        _ = browser.Key(enter);
        trace.Add((host.Explorers.Count == 1).ToString());
        try
        {
            _ = host.OpenExplorer(fixture.Data, new string[ExplorerTabs.TabLimit]);
        }
        catch (ArgumentOutOfRangeException)
        {
            trace.Add((host.Explorers.Count == 1).ToString());
        }

        return trace;
    }

    /// <summary>Uses the compact menu and a separate keyboard activation.</summary>
    /// <returns>Observed handoffs.</returns>
    private static List<string> CheckCompactWindows()
    {
        const int WindowOffset = 5;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var other = Directory.CreateDirectory(Path.Join(fixture.Data, "B folder")).FullName;
        fixture.Open();
        var plain = !CompactKey(fixture, 'I') && CompactKey(fixture, (char)SubmitKey);
        fixture.Wait(MovedFileCount);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, 1);
        _ = SendMessage(host.Panel, CommandMessage, FilesChanged, 0);
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(fixture.Count - WindowOffset);
        var trace = new List<string> { (plain && !fixture.Model.State.IsOpen && host.Explorers.Count == 1).ToString() };
        foreach (var browser in host.Explorers.Values)
        {
            trace.Add((browser.Directory == fixture.Child).ToString());
            browser.Activate(FilePart.Tab2);
            trace.Add((browser.Directory == other).ToString());
        }

        fixture.Open(MovedFileCount);
        fixture.ShiftDown = true;
        _ = CompactKey(fixture, (char)SubmitKey);
        trace.Add((host.Explorers.Count == InitialFileCount && !fixture.Model.State.IsOpen).ToString());
        fixture.Open(MovedFileCount);
        _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
        _ = CompactKey(fixture, (char)SubmitKey);
        trace.Add((host.Explorers.Count == InitialFileCount && fixture.Model.State.Page == ShellPage.Notifications).ToString());
        return trace;
    }
}
