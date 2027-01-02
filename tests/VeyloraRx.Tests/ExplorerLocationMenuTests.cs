// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks context commands scoped to a folder or a published search.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Targets the open directory independently from the selected file.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CurrentFolderProperties()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            var host = fixture.Host;
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            SelectBrowserRow(browser, 1);
            fixture.Popup = static (_, _, _, _) => Desktop.FolderProperties;
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            var requests = fixture.PropertyRequests;
            return [(requests.Count == InitialFileCount).ToString(), (requests[0] == (browser.Window, fixture.Data)).ToString(), (requests[1] == (host.Bar, fixture.Data)).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Prevents a filter from silently truncating the search expression.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilterAtEditLimit()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Archive = Desktop.FilterStart + 5;
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var search = GetDlgItem(browser.Window, BrowserSearch);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SetWindowText(search, new('z', Desktop.InputLength));
            WaitBrowser(fixture, browser, 0);
            var blocked = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                blocked = GetMenuState(menu, Archive, 0) == 1;
                return Desktop.FilterStart;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, InitialFileCount);
            return [blocked.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True");
    }

    /// <summary>Combines a name with two flags on indexed results and rejects stale folder commands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndexedCompoundFilter()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Archive = Desktop.FilterStart + 5;
            const int Offline = Desktop.FilterStart + 3;
            using var root = new SessionRoot();
            var volume = Directory.CreateDirectory(Path.Join(root.Path, "volume")).FullName;
            var file = Path.Join(volume, "IndexedReport.txt");
            File.WriteAllText(file, "test");
            File.SetAttributes(file, FileAttributes.Archive);
            File.WriteAllText(Path.Join(volume, "OtherReport.txt"), "other");
            var catalog = new DriveCatalog(Path.Join(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
            using var fixture = new FilesFixture(catalog);
            using var browser = fixture.Host.OpenExplorer(string.Empty);
            WaitBrowser(fixture, browser, 1);
            var search = GetDlgItem(browser.Window, BrowserSearch);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SetWindowText(search, "IndexedReport");
            WaitBrowser(fixture, browser, 1);
            fixture.Popup = static (_, _, _, _) => Archive;
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, 1);
            fixture.Popup = static (_, _, _, _) => Offline;
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, 0);
            var active = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                active = Checked(menu, Archive) && Checked(menu, Offline) && GetMenuState(menu, Desktop.FolderProperties, 0) == uint.MaxValue;
                return Offline;
            };
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            WaitBrowser(fixture, browser, 1);
            fixture.StopIndex();
            return [active.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True");
    }
}
