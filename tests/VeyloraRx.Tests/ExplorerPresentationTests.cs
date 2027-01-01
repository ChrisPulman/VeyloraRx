// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies per-window Explorer presentation choices on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks that the navigation toggle expands the list and preserves selection.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerNavigationPopup()
    {
        var trace = await SessionTrace(ToggleNavigationPane);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Applies and clears a folder filter through the native menu and edit control.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerFilterPopup()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Archive = Desktop.FilterStart + 5;
            using var fixture = new FilesFixture();
            File.SetAttributes(fixture.File, FileAttributes.Archive);
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var choice = Archive;
            var active = Desktop.FilterStart;
            var state = true;
            fixture.Popup = (menu, _, _, _) =>
            {
                state &= Checked(menu, active) && !Checked(menu, choice);
                return choice;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, 1);
            choice = Desktop.FilterStart;
            active = Archive;
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, InitialFileCount);
            return [state.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True");
    }

    /// <summary>Measures the list at a fixed width with and without the places rail.</summary>
    /// <returns>Checked states, dimensions and selection observations.</returns>
    private static unsafe List<string> ToggleNavigationPane()
    {
        const int DefaultDpi = 96;
        const int Width = 1400;
        const int Height = 800;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = browser.Handle(0x2E0, DefaultDpi, (nint)(&bounds));
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        var expected = true;
        var state = true;
        fixture.Popup = (menu, _, _, _) =>
        {
            state &= Checked(menu, Desktop.ViewNavigation) == expected;
            return Desktop.ViewNavigation;
        };
        _ = GetClientRect(list, out var before);
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        _ = GetClientRect(list, out var expanded);
        expected = false;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        _ = GetClientRect(list, out var restored);
        return [state.ToString(), (expanded.Right > before.Right).ToString(), (restored == before).ToString(), (SendMessage(list, SelectedFileCount, 0, 0) == 1).ToString()];
    }
}
