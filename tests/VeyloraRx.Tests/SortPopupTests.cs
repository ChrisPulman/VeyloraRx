// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks native folder sort menus on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Changes sort fields and directions while retaining the selected file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FolderSortPopupKeepsSelection()
    {
        var trace = await SessionTrace(CheckFolderSortPopup);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Does not offer folder sorting for the drive overview.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DriveOverviewHasNoSortPopup()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(string.Empty);
            WaitBrowser(fixture, browser, 1);
            var absent = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                absent = GetMenuState(menu, (uint)FilePart.Name, 0) == uint.MaxValue
                    && GetMenuState(menu, (uint)Desktop.SortAscending, 0) == uint.MaxValue;
                return (int)FilePart.Name;
            };
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            return [absent.ToString(), (browser.Directory.Length == 0 && browser.Ready).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Exercises the menu against a real owner-data list and two files.</summary>
    /// <returns>Checked menu states and selection observations.</returns>
    private static List<string> CheckFolderSortPopup()
    {
        const int Count = 3;
        const int LastFile = 2;
        const uint GetSelected = 0x187;
        using var fixture = new FilesFixture();
        var second = Path.Combine(fixture.Data, "Zulu.log");
        File.WriteAllText(second, string.Empty);
        File.SetLastWriteTimeUtc(second, DateTime.UnixEpoch);
        File.SetLastWriteTimeUtc(fixture.File, DateTime.UnixEpoch.AddDays(1));
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, Count);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        var trace = new List<string>();
        SortPopup(fixture, browser, (int)FilePart.Name, FilePart.Name, Desktop.SortAscending, trace);
        trace.Add(browser.Ready.ToString());
        SortPopup(fixture, browser, Desktop.SortDescending, FilePart.Name, Desktop.SortAscending, trace);
        WaitBrowser(fixture, browser, Count);
        trace.Add((SendMessage(list, GetSelected, LastFile, 0) == 1).ToString());
        SortPopup(fixture, browser, Desktop.SortDescending, FilePart.Name, Desktop.SortDescending, trace);
        trace.Add(browser.Ready.ToString());
        SortPopup(fixture, browser, (int)FilePart.Size, FilePart.Name, Desktop.SortDescending, trace);
        WaitBrowser(fixture, browser, Count);
        trace.Add((SendMessage(list, GetSelected, 1, 0) == 1).ToString());
        SortPopup(fixture, browser, Desktop.SortAscending, FilePart.Size, Desktop.SortDescending, trace);
        WaitBrowser(fixture, browser, Count);
        trace.Add((SendMessage(list, GetSelected, LastFile, 0) == 1).ToString());
        SortPopup(fixture, browser, (int)FilePart.Modified, FilePart.Size, Desktop.SortAscending, trace);
        WaitBrowser(fixture, browser, Count);
        SortPopup(fixture, browser, (int)FilePart.Type, FilePart.Modified, Desktop.SortDescending, trace);
        WaitBrowser(fixture, browser, Count);
        SortPopup(fixture, browser, (int)FilePart.Type, FilePart.Type, Desktop.SortAscending, trace);
        return trace;
    }

    /// <summary>Invokes the popup after recording both checked radio states.</summary>
    /// <param name="fixture">Private desktop and popup boundary.</param>
    /// <param name="browser">Explorer window.</param>
    /// <param name="command">Chosen menu command.</param>
    /// <param name="field">Expected checked sort field.</param>
    /// <param name="direction">Expected checked direction.</param>
    /// <param name="trace">Recorded observations.</param>
    private static void SortPopup(FilesFixture fixture, Desktop.ExplorerWindow browser, int command, FilePart field, int direction, List<string> trace)
    {
        const uint Checked = 0x8;
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        fixture.Popup = (menu, _, _, _) =>
        {
            var selectedField = GetMenuState(menu, (uint)field, 0);
            var selectedDirection = GetMenuState(menu, (uint)direction, 0);
            trace.Add((selectedField != uint.MaxValue && selectedDirection != uint.MaxValue
                && (selectedField & Checked) != 0 && (selectedDirection & Checked) != 0).ToString());
            return command;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
    }
}
