// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises Explorer shortcuts on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks folder creation, duplicate windows and protected combinations.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerFolderShortcuts()
    {
        var trace = await SessionTrace(CheckExplorerFolderShortcuts);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks search, address and refresh shortcuts.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerNavigationShortcuts()
    {
        var trace = await SessionTrace(CheckExplorerNavigationShortcuts);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Routes creation and duplication without creating a file.</summary>
    /// <returns>The ordered shortcut observations.</returns>
    private static List<string> CheckExplorerFolderShortcuts()
    {
        const int Repeat = 1 << 30;
        const int Escape = 0x1B;
        const int TextCharacters = 4;
        const int DefaultNameLength = 10;
        const int Windows = 2;
        const uint TextLength = 0x000E;
        const string TypedName = "Keep";
        using var fixture = new FilesFixture { ControlDown = true, ShiftDown = true };
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var address = GetDlgItem(browser.Window, LocationBox);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'N' };
        var trace = new List<string> { browser.Key(key).ToString(), (GetFocus() == address && SendMessage(address, TextLength, 0, 0) == DefaultNameLength).ToString() };
        _ = SetWindowText(address, TypedName);
        trace.Add((browser.Key(key with { Data = Repeat }) && SendMessage(address, TextLength, 0, 0) == TextCharacters).ToString());
        fixture.ControlDown = false;
        _ = browser.Key(new() { Window = address, Message = 0x100, Word = Escape });
        fixture.ControlDown = true;
        fixture.ShiftDown = false;
        trace.Add((browser.Key(key with { Data = Repeat }) && host.Explorers.Count == 1).ToString());
        fixture.WindowsDown = true;
        trace.Add((!browser.Key(key) && host.Explorers.Count == 1).ToString());
        fixture.WindowsDown = false;
        trace.Add((browser.Key(key) && host.Explorers.Count == Windows).ToString());
        var duplicate = false;
        foreach (var item in host.Explorers.Values)
        {
            duplicate |= item.Window != browser.Window && item.Directory == fixture.Data;
        }

        trace.Add(duplicate.ToString());
        trace.Add((!Directory.Exists(Path.Join(fixture.Data, TypedName))).ToString());
        return trace;
    }

    /// <summary>Routes navigation keys while recording focus and modifier handling.</summary>
    /// <returns>The ordered shortcut observations.</returns>
    private static List<string> CheckExplorerNavigationShortcuts()
    {
        const int Repeat = 1 << 30;
        const int F3 = 0x72;
        const int Escape = 0x1B;
        const uint AltDown = 0x104;
        using var fixture = new FilesFixture { ControlDown = true };
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var search = GetDlgItem(browser.Window, BrowserSearch);
        var address = GetDlgItem(browser.Window, LocationBox);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'E' };
        var trace = new List<string> { (browser.Key(key) && GetFocus() == search).ToString() };
        trace.Add((!browser.Key(key with { Message = AltDown, Word = 'D' })).ToString());
        fixture.ControlDown = false;
        _ = SetFocus(list);
        trace.Add((browser.Key(key with { Word = F3 }) && GetFocus() == search).ToString());
        trace.Add((browser.Key(key with { Message = AltDown, Word = 'D' }) && GetFocus() == address).ToString());
        _ = browser.Key(new() { Window = address, Message = 0x100, Word = Escape });
        fixture.ControlDown = true;
        trace.Add(browser.Key(key with { Word = 'R', Data = Repeat }).ToString());
        fixture.ShiftDown = true;
        trace.Add((!browser.Key(key with { Word = 'R' })).ToString());
        fixture.ShiftDown = false;
        fixture.WindowsDown = true;
        trace.Add((!browser.Key(key with { Word = 'R' })).ToString());
        fixture.WindowsDown = false;
        trace.Add(browser.Key(key with { Word = 'R' }).ToString());
        WaitBrowser(fixture, browser, InitialFileCount);
        return trace;
    }
}
