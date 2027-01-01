// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies menu resource ownership when native allocation or attachment fails.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Discards a hidden-item request interrupted by a Windows reveal before accepting a retry.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RevealCancelsHiddenItemsPopup()
    {
        var trace = await SessionTrace(static () =>
        {
            const int ShowHidden = 205;
            using var fixture = new FilesFixture();
            var hidden = Path.Combine(fixture.Data, "Hidden.txt");
            File.WriteAllText(hidden, string.Empty);
            File.SetAttributes(hidden, FileAttributes.Hidden);
            var host = fixture.Host;
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var results = new List<string>();
            void Show() => _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            fixture.Popup = (menu, _, _, _) =>
            {
                results.Add(Checked(menu, ShowHidden).ToString());
                _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
                return ShowHidden;
            };
            Show();
            results.Add(browser.Ready.ToString());
            fixture.Popup = (menu, _, _, _) =>
            {
                results.Add(Checked(menu, ShowHidden).ToString());
                return ShowHidden;
            };
            Show();
            WaitBrowser(fixture, browser, InitialFileCount + 1);
            Show();
            WaitBrowser(fixture, browser, InitialFileCount);
            return results;
        });
        await Assert.That(trace).IsEqualTo("False|True|False|True");
    }

    /// <summary>Checks a rejected submenu is released and the next popup remains usable.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailedExplorerSubmenusReleaseChildren()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var child = CreatePopupMenu();
            var rejected = Desktop.AttachSubmenu(0, child, "View");
            var released = child != 0 && rejected == 0 && DestroyMenu(child) == 0;
            fixture.FailPopup = true;
            browser.AppendPresentationMenus(0);
            fixture.FailPopup = false;
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var restored = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                restored = Checked(menu, Desktop.ViewDetails) && Checked(menu, Desktop.SortAscending);
                return Desktop.ViewCompact;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            return [released.ToString(), restored.ToString(), browser.Ready.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }
}
