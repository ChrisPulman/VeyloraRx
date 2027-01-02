// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks the standalone Explorer view submenu on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Selects every row presentation and verifies the checked command and native row height.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerContextViews()
    {
        var trace = await SessionTrace(CheckContextViews);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks pane and checkbox commands in consecutive popup invocations.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerContextViewToggles()
    {
        var trace = await SessionTrace(CheckContextViewToggles);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Keeps standalone view commands out of the compact menu.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactContextDoesNotOfferExplorerViews()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            fixture.Open();
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            var absent = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                absent = GetMenuState(menu, Desktop.ViewDetails, 0) == uint.MaxValue;
                absent &= GetMenuState(menu, Desktop.ViewTiles, 0) == uint.MaxValue;
                return Desktop.ViewTiles;
            };
            _ = SendMessage(fixture.Host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            return [absent.ToString(), (fixture.Host.Explorers.Count == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Invokes view selections in a single window and observes its independent peer.</summary>
    /// <returns>Selection, checked state, heights and peer observations.</returns>
    private static unsafe List<string> CheckContextViews()
    {
        const int Dpi = 96;
        const int Width = 1400;
        const int Height = 800;
        const uint DpiChanged = 0x2E0;
        const uint GetHeight = 0x1A1;
        const uint GetSelected = 0x187;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        using var peer = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        WaitBrowser(fixture, peer, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = browser.Handle(DpiChanged, Dpi, (nint)(&bounds));
        _ = peer.Handle(DpiChanged, Dpi, (nint)(&bounds));
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var otherList = GetDlgItem(peer.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        int[] commands =
        [
            Desktop.ViewCompact,
            Desktop.ViewContent,
            Desktop.ViewList,
            Desktop.ViewTiles,
            Desktop.ViewSmallIcons,
            Desktop.ViewMediumIcons,
            Desktop.ViewLargeIcons,
            Desktop.ViewExtraLargeIcons,
            Desktop.ViewDetails,
        ];

        var previous = Desktop.ViewDetails;
        var checkedStates = true;
        var rowHeights = true;
        var selections = true;
        var requested = 0;
        fixture.Popup = (menu, _, _, _) =>
        {
            checkedStates &= Checked(menu, previous);
            foreach (var choice in commands)
            {
                checkedStates &= choice == previous || !Checked(menu, choice);
            }

            return requested;
        };
        for (var i = 0; i < commands.Length; i++)
        {
            requested = commands[i];
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            list = GetDlgItem(browser.Window, Desktop.FolderList);
            previous = requested;
            rowHeights &= SendMessage(list, GetHeight, 0, 0) == ExplorerRows.FromCommand(requested).Height;
            selections &= SendMessage(list, SelectedFileCount, 0, 0) == 1 && SendMessage(list, GetSelected, 1, 0) > 0;
        }

        var unchanged = SendMessage(otherList, GetHeight, 0, 0) == ExplorerRows.Details.Height;
        return [checkedStates.ToString(), rowHeights.ToString(), selections.ToString(), unchanged.ToString()];
    }

    /// <summary>Reopens the menu to verify updated toggle state and the selected row.</summary>
    /// <returns>Toggle and selection observations.</returns>
    private static List<string> CheckContextViewToggles()
    {
        const uint GetSelected = 0x187;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        var expectChecks = false;
        var expectDetails = true;
        var state = true;
        var command = (int)FilePart.Checks;
        fixture.Popup = (menu, _, _, _) =>
        {
            state &= Checked(menu, (int)FilePart.Checks) == expectChecks;
            state &= Checked(menu, (int)FilePart.Details) == expectDetails;
            return command;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        expectChecks = true;
        command = (int)FilePart.Details;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        expectDetails = false;
        command = (int)FilePart.Checks;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        expectChecks = false;
        command = (int)FilePart.Details;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        expectDetails = true;
        command = 0;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        return [state.ToString(), (SendMessage(list, SelectedFileCount, 0, 0) == 1).ToString(), (SendMessage(list, GetSelected, 1, 0) > 0).ToString()];
    }

    /// <summary>Reads the native checked state of a command by identifier.</summary>
    /// <param name="menu">Popup menu.</param>
    /// <param name="command">Command identifier.</param>
    /// <returns>Whether the enabled command is checked.</returns>
    private static bool Checked(nint menu, int command)
    {
        const uint CheckedFlag = 0x8;
        var state = GetMenuState(menu, (uint)command, 0);
        return state != uint.MaxValue && (state & CheckedFlag) != 0;
    }
}
