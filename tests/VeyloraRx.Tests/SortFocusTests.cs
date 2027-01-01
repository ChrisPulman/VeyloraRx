// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks keyboard focus and selection during folder sorting.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Preserves an unselected keyboard target while reversing file order.</summary>
    /// <param name="selected">Whether another file is selected.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReverseSortPreservesUnselectedFocus(bool selected)
    {
        var trace = await SessionTrace(() => CheckReverseSortFocus(selected));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Changes the display order in a private Explorer window.</summary>
    /// <param name="selected">Whether a second file is selected.</param>
    /// <returns>Focus and selection observations.</returns>
    private static List<string> CheckReverseSortFocus(bool selected)
    {
        const int Total = 3;
        const int FocusBefore = 1;
        const int FocusAfter = 2;
        const int MarkBefore = 2;
        const int MarkAfter = 1;
        const uint GetSelected = 0x187;
        const uint GetAnchor = 0x19D;
        const uint SetAnchor = 0x19C;
        const uint GetCaret = 0x19F;
        const uint SetCaret = 0x19E;
        using var fixture = new FilesFixture();
        File.WriteAllText(Path.Join(fixture.Data, "Zulu.txt"), string.Empty);
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, Total);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        if (selected)
        {
            _ = SendMessage(list, SetBrowserSelection, 1, MarkBefore);
        }

        _ = SendMessage(list, SetCaret, FocusBefore, 0);
        _ = SendMessage(list, SetAnchor, FocusBefore, 0);
        var trace = new List<string>
        {
            (SendMessage(list, GetCaret, 0, 0) == FocusBefore).ToString(),
            (SendMessage(list, GetAnchor, 0, 0) == FocusBefore).ToString(),
            (SendMessage(list, GetSelected, FocusBefore, 0) == 0).ToString(),
        };
        browser.Activate(FilePart.Name);
        WaitBrowser(fixture, browser, Total);
        trace.Add((SendMessage(list, GetCaret, 0, 0) == FocusAfter).ToString());
        trace.Add((SendMessage(list, GetAnchor, 0, 0) == FocusAfter).ToString());
        trace.Add((SendMessage(list, GetSelected, MarkAfter, 0) == (selected ? 1 : 0)
            && SendMessage(list, GetSelected, FocusAfter, 0) == 0).ToString());
        return trace;
    }
}
