// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks registered options from both file list menus.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Routes Windows options without starting external applications.</summary>
    /// <param name="compact">Use the launcher file list.</param>
    /// <param name="fail">Simulate an unavailable Windows destination.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task FileOptionsHandoff(bool compact, bool fail)
    {
        var trace = await SessionTrace(() =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            fixture.FailLaunch = fail;
            var available = true;
            int[] commands = [Desktop.FolderOptions, Desktop.IndexingOptions];
            foreach (var command in commands)
            {
                if (compact && command == Desktop.IndexingOptions)
                {
                    fixture.Open(InitialFileCount);
                }
                else if (compact)
                {
                    fixture.Open();
                    fixture.Host.Navigate(fixture.Data);
                    fixture.Wait(InitialFileCount);
                }

                var owner = compact ? fixture.Host.Panel : browser.Window;
                var list = compact ? fixture.List : GetDlgItem(browser.Window, Desktop.FolderList);
                fixture.Popup = (menu, _, _, _) =>
                {
                    available &= GetMenuState(menu, Desktop.FolderOptions, 0) == 0;
                    available &= GetMenuState(menu, Desktop.IndexingOptions, 0) == 0;
                    return command;
                };
                _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
            }

            var routed = fixture.PlaceRequests.SequenceEqual(["panel-folder-options", "panel-indexing-options"]);
            var state = !compact || (fail ? fixture.Model.State.Page == ShellPage.Notifications : !fixture.Model.State.IsOpen);
            return [available.ToString(), routed.ToString(), state.ToString(), (browser.Directory == fixture.Data).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Rejects an options command after the captured selection changes.</summary>
    /// <param name="compact">Use the launcher file list.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FileOptionsRevalidateSelection(bool compact)
    {
        var trace = await SessionTrace(() =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            if (compact)
            {
                fixture.Open();
                fixture.Host.Navigate(fixture.Data);
                fixture.Wait(InitialFileCount);
            }

            var owner = compact ? fixture.Host.Panel : browser.Window;
            var list = compact ? fixture.List : GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, 0);
            fixture.Popup = (_, _, _, _) =>
            {
                _ = SendMessage(list, SetBrowserSelection, 0, -1);
                return Desktop.FolderOptions;
            };
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
            fixture.Popup = static (_, _, _, _) => 0;
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
            return [(fixture.PlaceRequests.Count == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True");
    }
}
