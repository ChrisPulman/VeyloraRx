// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies active tab movement and closing groups without replacing the current view.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Moves the active history and restores neighbouring histories after a group close.</summary>
    /// <returns>Tab state assertions.</returns>
    [Test]
    public async Task RestoreTabGroup()
    {
        const string First = "One";
        const string Second = "Two";
        const string Third = "Three";
        const string Query = "filter";
        const int Last = 2;
        var tabs = new ExplorerTabs();
        await Assert.That(tabs.CanRun(0)).IsFalse();
        await Assert.That(tabs.CanRun(ExplorerTabBindings.Close)).IsFalse();
        tabs.Visit(First);
        tabs.Filter = Query;
        await Assert.That(tabs.AddFolders([Second, Third])).IsTrue();
        tabs.Visit(First);
        await Assert.That(tabs.Back()).IsTrue();
        tabs.Filter = Second;
        await Assert.That(tabs.MoveActive(true)).IsTrue();
        await Assert.That(tabs.MoveActive(true)).IsFalse();
        await Assert.That(tabs.Selected).IsEqualTo(Last);
        await Assert.That(tabs.Filter).IsEqualTo(Second);
        await Assert.That(tabs.CanForward).IsTrue();
        await Assert.That(tabs.MoveActive(false)).IsTrue();
        tabs.CloseNeighbours(true);
        await Assert.That(tabs.Count).IsEqualTo(1);
        await Assert.That(tabs.Path).IsEqualTo(Second);
        await Assert.That(tabs.MoveActive(false)).IsFalse();
        await Assert.That(tabs.Reopen()).IsTrue();
        await Assert.That(tabs.Filter).IsEqualTo(Query);
        await Assert.That(tabs.Reopen()).IsTrue();
        await Assert.That(tabs[0]).IsEqualTo(First);
        await Assert.That(tabs[1]).IsEqualTo(Second);
        await Assert.That(tabs[Last]).IsEqualTo(Third);
        await Assert.That(tabs.Select(1)).IsTrue();
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(First);
        tabs.CloseNeighbours(false);
        await Assert.That(tabs.Count).IsEqualTo(Last);
        await Assert.That(tabs.MoveActive(false)).IsTrue();
        await Assert.That(tabs.Reopen()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(Third);
    }

    /// <summary>Reuses the caption during reordering and invalidates it on navigation.</summary>
    /// <returns>Allocation and history assertions.</returns>
    [Test]
    public async Task ReorderWithoutAllocatingCaptions()
    {
        const string Caption = "Second";
        var tabs = new ExplorerTabs();
        tabs.Visit(@"C:\Projects\First");
        await Assert.That(tabs.AddFolders([@"D:\Data\Second"])).IsTrue();
        await Assert.That(tabs.Caption(0)).IsEqualTo("First");
        await Assert.That(tabs.Caption(1)).IsEqualTo(Caption);
        _ = tabs.MoveActive(false);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var first = tabs.Caption(1);
        _ = tabs.MoveActive(true);
        var second = tabs.Caption(1);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(first).IsEqualTo("First");
        await Assert.That(second).IsEqualTo(Caption);
        tabs.Visit(@"D:\Data\Third");
        await Assert.That(tabs.Caption(1)).IsEqualTo("Third");
        _ = tabs.Back();
        await Assert.That(tabs.Caption(1)).IsEqualTo(Caption);
        _ = tabs.Forward();
        await Assert.That(tabs.Caption(1)).IsEqualTo("Third");
    }

    /// <summary>Exercises menu states, keyboard routing and selection retention in a native window.</summary>
    /// <returns>Assertions after the private desktop closes.</returns>
    [Test]
    public async Task OrganizeBrowserTabs()
    {
        var trace = await SessionTrace(ExerciseTabOrder);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Routes tab commands through the actual file window on the test desktop.</summary>
    /// <returns>Observed menu and list invariants.</returns>
    private static List<string> ExerciseTabOrder()
    {
        const int Up = 0x21;
        const int Down = 0x22;
        const int Repeat = 1 << 30;
        const uint Selected = 0x187;
        using var fixture = new FilesFixture { ControlDown = true, ShiftDown = true };
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data, [fixture.Child, fixture.Child]);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        SelectBrowserRow(browser, 1);
        var trace = new List<string>();
        bool Press(int key, int data = 0) => host.RouteKey(new() { Window = list, Message = 0x100, Word = (nuint)key, Data = data }, out _);
        void Choose(int command, bool enabled)
        {
            fixture.Popup = (menu, _, _, _) =>
            {
                trace.Add((GetMenuState(menu, (uint)command, 0) == (enabled ? 0U : 1U)).ToString());
                return command;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        }

        trace.Add((Press(Up) && Press(Down) && Press(Down, Repeat)).ToString());
        Choose(ExplorerTabBindings.MoveLeft, true);
        Choose(ExplorerTabBindings.MoveLeft, false);
        Choose(ExplorerTabBindings.MoveRight, true);
        Choose(ExplorerTabBindings.CloseRight, true);
        trace.Add((browser.FreeTabs == ExplorerTabs.TabLimit - InitialFileCount).ToString());
        Choose(ExplorerTabBindings.CloseOthers, true);
        Choose(ExplorerTabBindings.CloseOthers, false);
        trace.Add((browser.Ready && browser.Directory == fixture.Data && SendMessage(list, Selected, 1, 0) == 1).ToString());
        trace.Add((Press('T') && browser.Directory == fixture.Child).ToString());
        WaitBrowser(fixture, browser, 0);
        return trace;
    }
}
