// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises folder navigation commands from the native context menu.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Opens a selected folder in a separate compact window and rejects mixed selections.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactFolderContextWindow()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            var host = fixture.Host;
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            const uint Unavailable = 0x3;
            var enabled = false;
            var tabsHidden = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                enabled = (GetMenuState(menu, (uint)FilePart.FolderWindow, 0) & Unavailable) == 0;
                tabsHidden = GetMenuState(menu, (uint)FilePart.FolderTabs, 0) == uint.MaxValue;
                return (int)FilePart.FolderWindow;
            };
            _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            var browser = LocationWindow(host, 0);
            var correct = enabled && browser.Directory == fixture.Child;
            fixture.Open(InitialFileCount);
            _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 1);
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            var mixed = !enabled && host.Explorers.Count == 1;
            _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 1);
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            return [correct.ToString(), mixed.ToString(), (!enabled && tabsHidden && host.Explorers.Count == 1).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Opens two selected folders in tabs and an independent window.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task BrowserFolderContextTabsAndWindow()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            var host = fixture.Host;
            var second = Directory.CreateDirectory(Path.Combine(fixture.Data, "B folder")).FullName;
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, MovedFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, 0);
            _ = SendMessage(list, SetBrowserSelection, 1, 1);
            const uint Unavailable = 0x3;
            var enabled = false;
            var command = FilePart.FolderTabs;
            fixture.Popup = (menu, _, _, _) =>
            {
                enabled = (GetMenuState(menu, (uint)command, 0) & Unavailable) == 0;
                return (int)command;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            var firstTab = enabled && browser.Directory == fixture.Child;
            browser.Activate(FilePart.Tab3);
            var secondTab = browser.Directory == second;
            browser.Activate(FilePart.Tab1);
            WaitBrowser(fixture, browser, MovedFileCount);
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, 0);
            _ = SendMessage(list, SetBrowserSelection, 1, 1);
            command = FilePart.FolderWindow;
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            var independent = LocationWindow(host, browser.Window);
            var window = enabled && independent.Directory == fixture.Child;
            independent.Activate(FilePart.Tab2);
            window &= independent.Directory == second;
            return [firstTab.ToString(), secondTab.ToString(), window.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Leaves the current tab intact when no more tabs fit.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task BrowserFolderContextFullTabs()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            for (var tab = 1; tab < ExplorerTabs.TabLimit; tab++)
            {
                browser.Activate(FilePart.NewTab);
            }

            browser.Activate(FilePart.Tab1);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, 0);
            var absent = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                absent = GetMenuState(menu, (uint)FilePart.FolderTabs, 0) == uint.MaxValue
                    && GetMenuState(menu, Desktop.LocationTab, 0) == uint.MaxValue;
                return (int)FilePart.FolderTabs;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            return [(browser.Directory == fixture.Data).ToString(), (absent && fixture.Host.Explorers.Count == 1).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }
}
