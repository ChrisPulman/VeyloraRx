// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises Open Location from the native file context menu.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Rejects stale targets and prevents navigation above the drive root.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MissingLocationDoesNotSelectAnotherItem()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture(cloud: static () => [new("Root", BrowseLocation, @"C:\")]);
            fixture.Open(InitialFileCount);
            var host = fixture.Host;
            _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);
            var absent = false;
            fixture.Popup = (menu, _, _, _) =>
            {
                absent = GetMenuState(menu, Desktop.OpenLocation, 0) == uint.MaxValue;
                return Desktop.OpenLocation;
            };
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
            var rejected = absent && host.Explorers.Count == 0;
            var focus = new FolderFocus(Path.GetFileName(fixture.File), true, false);
            using var browser = host.OpenExplorer(fixture.Data, focus: focus);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var selected = SendMessage(list, SelectedFileCount, 0, 0);
            return [rejected.ToString(), selected.ToString(), new FolderView("Unavailable").Locate(focus).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|0|-1");
    }

    /// <summary>Opens a file and folder in independent windows and rejects a batch selection.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FileContextOpenLocation()
    {
        var trace = await SessionTrace(TraceOpenLocation);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Locates an indexed search hit without starting a second cache worker.</summary>
    /// <param name="tab">Use an adjacent destination tab instead of another window.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IndexedLocationKeepsSearchAndWorker(bool tab)
    {
        var trace = await SessionTrace(() =>
        {
            const uint TextLength = 0xE;
            const string Query = "Report";
            using var root = new SessionRoot();
            var volume = Directory.CreateDirectory(Path.Combine(root.Path, "volume")).FullName;
            File.WriteAllText(Path.Combine(volume, "A.txt"), string.Empty);
            File.WriteAllText(Path.Combine(volume, "Report.txt"), string.Empty);
            var catalog = new DriveCatalog(Path.Combine(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
            using var fixture = new FilesFixture(catalog);
            var host = fixture.Host;
            using var search = host.OpenExplorer(string.Empty);
            var edit = GetDlgItem(search.Window, BrowserSearch);
            _ = SetWindowText(edit, Query);
            WaitBrowser(fixture, search, 1);
            var worker = host.DriveWorker;
            fixture.Popup = (_, _, _, _) => tab ? Desktop.LocationTab : Desktop.OpenLocation;
            var list = GetDlgItem(search.Window, Desktop.FolderList);
            _ = SendMessage(search.Window, Desktop.FileContextMessage, (nuint)list, -1);
            var browser = tab ? search : LocationWindow(host, search.Window);
            WaitBrowser(fixture, browser, InitialFileCount);
            var destination = GetDlgItem(browser.Window, Desktop.FolderList);
            var selected = SendMessage(destination, 0x187, 1, 0);
            var opened = browser.Directory == volume && SendMessage(GetDlgItem(browser.Window, BrowserSearch), TextLength, 0, 0) == 0;
            if (tab)
            {
                opened &= host.Explorers.Count == 1;
                search.Activate(FilePart.Tab1);
                WaitBrowser(fixture, search, 1);
            }

            var retained = SendMessage(edit, TextLength, 0, 0) == Query.Length && search.Directory.Length == 0 && SendMessage(list, FileCountMessage, 0, 0) == 1;
            var shared = ReferenceEquals(worker, host.DriveWorker);
            catalog.Stop();
            var stopped = SpinWait.SpinUntil(() => worker.IsCompletedSuccessfully, TimeSpan.FromSeconds(BrowserTimeout));
            return [opened.ToString(), (selected > 0).ToString(), retained.ToString(), (shared && stopped).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Verifies parent navigation restores a non-first folder and the native range anchor.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ParentRestoresFolderLocation()
    {
        var trace = await SessionTrace(static () =>
        {
            const uint GetCaret = 0x19F;
            const uint GetAnchor = 0x19D;
            using var fixture = new FilesFixture();
            var child = Directory.CreateDirectory(Path.Combine(fixture.Data, "Second")).FullName;
            using var browser = fixture.Host.OpenExplorer(child);
            WaitBrowser(fixture, browser, 0);
            browser.Activate(FilePart.Up);
            WaitBrowser(fixture, browser, InitialFileCount + 1);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            return [SendMessage(list, GetCaret, 0, 0).ToString(), SendMessage(list, GetAnchor, 0, 0).ToString(), SendMessage(list, 0x187, 1, 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("1|1|1");
    }

    /// <summary>Invokes the shared popup on both surfaces and reads native selection bits.</summary>
    /// <returns>Observed menu, window and selection state.</returns>
    private static List<string> TraceOpenLocation()
    {
        const uint GetSelected = 0x187;
        const uint Unavailable = 0x3;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var trace = new List<string>();
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var enabled = false;
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add((((GetMenuState(menu, Desktop.OpenLocation, 0) & Unavailable) == 0) == enabled).ToString());
            return Desktop.OpenLocation;
        };

        void Invoke(nint owner, nint list, int row)
        {
            enabled = row >= 0;
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, row);
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        }

        Invoke(host.Panel, fixture.List, 1);
        var fromCompact = LocationWindow(host, 0);
        WaitBrowser(fixture, fromCompact, InitialFileCount);
        var list = GetDlgItem(fromCompact.Window, Desktop.FolderList);
        trace.Add((fromCompact.Directory == fixture.Data && SendMessage(list, GetSelected, 1, 0) > 0).ToString());
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == 1).ToString());
        Invoke(host.Panel, fixture.List, -1);
        trace.Add((host.Explorers.Count == 1).ToString());
        fixture.FailFeed = true;
        Invoke(fromCompact.Window, list, 0);
        trace.Add((host.Explorers.Count == 1).ToString());
        fixture.FailFeed = false;
        Invoke(fromCompact.Window, list, 0);
        var fromFolder = LocationWindow(host, fromCompact.Window);
        WaitBrowser(fixture, fromFolder, InitialFileCount);
        var folderList = GetDlgItem(fromFolder.Window, Desktop.FolderList);
        trace.Add((fromFolder.Directory == fixture.Data && SendMessage(folderList, GetSelected, 0, 0) > 0).ToString());
        trace.Add((SendMessage(folderList, SelectedFileCount, 0, 0) == 1).ToString());
        trace.Add((fromCompact.Directory == fixture.Data && IsWindowVisible(fromCompact.Window) != 0).ToString());
        Invoke(fromCompact.Window, list, -1);
        trace.Add((host.Explorers.Count == InitialFileCount && fixture.Launches.Count == 0).ToString());
        return trace;
    }

    /// <summary>Finds the new Explorer without relying on dictionary order.</summary>
    /// <param name="host">Private desktop.</param>
    /// <param name="original">Window to skip.</param>
    /// <returns>The new window.</returns>
    /// <exception cref="InvalidOperationException">The command did not open a window.</exception>
    private static Desktop.ExplorerWindow LocationWindow(Desktop host, nint original)
    {
        foreach (var pair in host.Explorers)
        {
            if (pair.Key != original)
            {
                return pair.Value;
            }
        }

        throw new InvalidOperationException("Missing location window.");
    }
}
