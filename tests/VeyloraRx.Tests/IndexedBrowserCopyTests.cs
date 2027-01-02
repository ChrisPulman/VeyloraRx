// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks copying indexed results from a standalone Explorer window.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Copies selected indexed files through toolbar, context menu and keyboard commands.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserCopiesIndexedResults()
    {
        var trace = await SessionTrace(CopyIndexedResults);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Uses a private catalog and simulated clipboard with real file transfers.</summary>
    /// <returns>Observed command and transfer behavior.</returns>
    private static List<string> CopyIndexedResults()
    {
        const uint Unavailable = 0x3;
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Join(root.Path, "volume")).FullName;
        var first = Path.Join(Directory.CreateDirectory(Path.Join(volume, "one")).FullName, "IndexedCopyOne.txt");
        var second = Path.Join(Directory.CreateDirectory(Path.Join(volume, "two")).FullName, "IndexedCopyTwo.txt");
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        var catalog = new DriveCatalog(Path.Join(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
        using var fixture = new FilesFixture(catalog) { ControlDown = true };
        using var browser = fixture.Host.OpenExplorer(string.Empty);
        WaitBrowser(fixture, browser, 1);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var search = GetDlgItem(browser.Window, BrowserSearch);
        const int ExpectedCopies = 3;
        var writes = fixture.FileWrites;
        _ = SendMessage(list, SetBrowserSelection, 1, 0);
        TryClipboardActions(browser);
        var trace = new List<string> { ((writes.Count, fixture.FileReads.Count) == (0, 0)).ToString() };

        _ = SetWindowText(search, "IndexedCopy");
        WaitBrowser(fixture, browser, InitialFileCount);
        SelectBrowserRow(browser, 0);
        browser.Activate(FilePart.Copy);
        trace.Add(((writes.Count, writes[0].Owner, writes[0].Paths.Length) == (1, browser.Window, 1) && (writes[0].Paths[0] == first || writes[0].Paths[0] == second)).ToString());

        var copyEnabled = false;
        var cutUnavailable = false;
        var pasteUnavailable = false;
        fixture.Popup = (menu, _, _, _) =>
        {
            copyEnabled = (GetMenuState(menu, (uint)FilePart.Copy, 0) & Unavailable) == 0;
            cutUnavailable = (GetMenuState(menu, (uint)FilePart.Cut, 0) & Unavailable) != 0;
            pasteUnavailable = (GetMenuState(menu, (uint)FilePart.Paste, 0) & Unavailable) != 0;
            browser.RefreshIndex();
            WaitBrowser(fixture, browser, InitialFileCount);
            return (int)FilePart.Copy;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((copyEnabled && writes.Count == 2 && writes[1].Paths.SequenceEqual(writes[0].Paths)).ToString());
        trace.Add((cutUnavailable && pasteUnavailable).ToString());

        RefreshSelectedBatch(fixture, browser, list);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'C' };
        trace.Add(browser.Key(key).ToString());
        trace.Add((writes.Count == ExpectedCopies && writes[^1].Owner == browser.Window && ContainsBothHits(writes[^1].Paths, first, second)).ToString());
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        TryClipboardActions(browser);
        trace.Add(((writes.Count, fixture.FileReads.Count) == (ExpectedCopies, 0)).ToString());

        using var destination = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, destination, 0);
        destination.Activate(FilePart.Paste);
        fixture.Complete();
        var copiedFirst = Path.Join(fixture.Child, Path.GetFileName(first));
        var copiedSecond = Path.Join(fixture.Child, Path.GetFileName(second));
        trace.Add(((File.ReadAllText(copiedFirst), File.ReadAllText(copiedSecond)) == ("first", "second")).ToString());
        trace.Add((File.Exists(first) && File.Exists(second)).ToString());
        fixture.StopIndex();
        return trace;
    }

    /// <summary>Refreshes the complete selection through the same route as an index notification.</summary>
    /// <param name="fixture">Isolated shell session.</param>
    /// <param name="browser">Standalone file window.</param>
    /// <param name="list">Result list.</param>
    private static void RefreshSelectedBatch(FilesFixture fixture, Desktop.ExplorerWindow browser, nint list)
    {
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        browser.RefreshIndex();
        WaitBrowser(fixture, browser, InitialFileCount);
    }

    /// <summary>Checks copy, cut and paste commands with no transferable selection.</summary>
    /// <param name="browser">Isolated browser.</param>
    private static void TryClipboardActions(Desktop.ExplorerWindow browser)
    {
        browser.Activate(FilePart.Copy);
        browser.Activate(FilePart.Cut);
        browser.Activate(FilePart.Paste);
    }
}
