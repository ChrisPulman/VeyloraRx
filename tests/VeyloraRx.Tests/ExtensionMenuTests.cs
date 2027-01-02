// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks extension visibility in independent Explorer windows.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Changes extension visibility while preserving the selection and actual file path.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerExtensionMenuIsIndependent()
    {
        var trace = await SessionTrace(CheckExplorerExtensionMenu);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Paints every layout and uses Copy as path after hiding extensions.</summary>
    /// <returns>Checked states, request, selection and path observations.</returns>
    private static List<string> CheckExplorerExtensionMenu()
    {
        const uint GetSelected = 0x187;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        using var peer = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        WaitBrowser(fixture, peer, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var other = GetDlgItem(peer.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        var revision = fixture.Revision;
        var requested = Desktop.ViewExtensions;
        var observed = false;
        fixture.Popup = (menu, _, _, _) =>
        {
            observed = Checked(menu, Desktop.ViewExtensions);
            return requested;
        };

        static void Show(nint owner, nint target) =>
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)target, -1);

        Show(browser.Window, list);
        var initiallyChecked = observed;
        var ready = browser.Ready && peer.Ready;
        int[] layouts =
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
        var hidden = true;
        foreach (var layout in layouts)
        {
            requested = layout;
            Show(browser.Window, list);
            list = GetDlgItem(browser.Window, Desktop.FolderList);
            hidden &= !observed;
            _ = InvalidateRect(list, 0, 0);
            _ = UpdateWindow(list);
            ready &= browser.Ready;
        }

        browser.Activate(FilePart.CopyPath);
        var fullPath = fixture.PathWrites.Count == 1 && fixture.PathWrites[0].Text == $"\"{fixture.File}\"";
        var selected = SendMessage(list, SelectedFileCount, 0, 0) == 1 && SendMessage(list, GetSelected, 1, 0) > 0;
        requested = 0;
        Show(peer.Window, other);
        var independent = observed;
        var noRequest = ready && fixture.Revision == revision;
        return [initiallyChecked.ToString(), hidden.ToString(), selected.ToString(), fullPath.ToString(), independent.ToString(), noRequest.ToString()];
    }
}
