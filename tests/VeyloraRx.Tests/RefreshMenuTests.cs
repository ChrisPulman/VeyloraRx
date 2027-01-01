// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks refresh commands on the two native file context menus.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Refreshes compact Files with zero and one selected rows.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactContextRefresh()
    {
        var trace = await SessionTrace(static () => TraceContextRefresh(false));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Refreshes standalone Explorer with zero and one selected rows.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerContextRefresh()
    {
        var trace = await SessionTrace(static () => TraceContextRefresh(true));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Invokes the menu on a private desktop and waits for each worker generation.</summary>
    /// <param name="standalone">Whether to use a separate Explorer window.</param>
    /// <returns>Menu, worker and selection observations.</returns>
    private static List<string> TraceContextRefresh(bool standalone)
    {
        const uint Unavailable = 0x3;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        if (!standalone)
        {
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
        }

        using var browser = standalone ? host.OpenExplorer(fixture.Data) : null;
        if (browser is not null)
        {
            WaitBrowser(fixture, browser, InitialFileCount);
        }

        var owner = browser?.Window ?? host.Panel;
        var list = browser is null ? fixture.List : GetDlgItem(browser.Window, Desktop.FolderList);
        var trace = new List<string>();
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add(((GetMenuState(menu, (uint)FilePart.Refresh, 0) & Unavailable) == 0).ToString());
            return (int)FilePart.Refresh;
        };

        for (var count = 0; count <= 1; count++)
        {
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            if (count == 1)
            {
                _ = SendMessage(list, SetBrowserSelection, 1, 0);
            }

            var revision = fixture.Revision;
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
            var requested = browser is not { Ready: true };
            var completed = SpinWait.SpinUntil(
                () =>
                {
                    var published = fixture.Revision != revision;
                    host.Drain();
                    return browser?.Ready ?? published;
                },
                TimeSpan.FromSeconds(BrowserTimeout));
            trace.Add(requested.ToString());
            trace.Add(completed.ToString());
            trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == count).ToString());
        }

        return trace;
    }
}
