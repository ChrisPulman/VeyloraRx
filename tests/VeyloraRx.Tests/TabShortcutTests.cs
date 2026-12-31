// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks keyboard navigation from native Explorer controls.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks cycling, direct access, reopening, repeats and protected combinations.</summary>
    /// <returns>Assertions after the desktop closes.</returns>
    [Test]
    public async Task ExplorerTabShortcuts()
    {
        var trace = await SessionTrace(ExerciseTabShortcuts);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Routes keys through a window with two distinct folders.</summary>
    /// <returns>Navigation observations.</returns>
    private static List<string> ExerciseTabShortcuts()
    {
        const int Repeat = 1 << 30;
        const int Tab = 0x09;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data, [fixture.Child]);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var search = GetDlgItem(browser.Window, BrowserSearch);
        var address = GetDlgItem(browser.Window, LocationBox);
        bool Press(nint target, int key, int data = 0) =>
            host.RouteKey(new() { Window = target, Message = 0x100, Word = (nuint)key, Data = data }, out _);

        bool NavigateTo(nint target, int key, string expected) => Press(target, key) && browser.Directory == expected;
        var trace = new List<string> { NavigateTo(search, Tab, fixture.Child).ToString() };
        trace.Add(NavigateTo(list, Tab, fixture.Data).ToString());
        fixture.ShiftDown = true;
        trace.Add(NavigateTo(address, Tab, fixture.Child).ToString());
        trace.Add((!Press(list, 'W') && !Press(list, '1')).ToString());
        fixture.ShiftDown = false;
        trace.Add(NavigateTo(list, '1', fixture.Data).ToString());
        trace.Add(NavigateTo(list, '9', fixture.Child).ToString());
        trace.Add((Press(list, '8') && Press(list, 'W', Repeat) && browser.Directory == fixture.Child).ToString());
        fixture.WindowsDown = true;
        var protectedKey = new NativeMessage { Window = search, Message = 0x100, Word = Tab };
        trace.Add((!host.RouteKey(protectedKey, out var bypass) && bypass && !Press(list, 'W')).ToString());
        fixture.WindowsDown = false;
        trace.Add(NavigateTo(list, 'W', fixture.Data).ToString());
        fixture.ShiftDown = true;
        trace.Add(NavigateTo(list, 'T', fixture.Child).ToString());
        WaitBrowser(fixture, browser, 0);
        return trace;
    }
}
