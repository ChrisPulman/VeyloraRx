// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises native list selection on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks independent windows, pointer and keyboard toggles and the shifted icon boundary.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerItemChecks()
    {
        var trace = await SessionTrace(CheckItems);
        await Assert.That(trace).IsEqualTo("True|True|1|2|2|1|1|2|False|False|2|True|1|2|True|1|1");
    }

    /// <summary>Exercises two real list boxes without invoking an external application.</summary>
    /// <returns>Consumed inputs and native selection counts.</returns>
    private static unsafe List<string> CheckItems()
    {
        const uint Down = 0x201;
        const uint Double = 0x203;
        const uint Up = 0x202;
        const uint Height = 0x1A1;
        const uint Count = 0x190;
        const int Bits = 16;
        const int Repeat = 1 << 30;
        const int Width = 1400;
        const int Tall = 780;
        const int Dpi = 144;
        const int IconStart = 36;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        using var other = fixture.Host.OpenExplorer(fixture.Data);
        var frame = browser.Window;
        var list = GetDlgItem(frame, Desktop.FolderList);
        var click = new NativeMessage { Window = list, Message = Down, Word = 1, Data = 1 };
        browser.Activate(FilePart.Checks);
        var trace = new List<string> { browser.Key(click).ToString() };
        WaitBrowser(fixture, browser, InitialFileCount);
        WaitBrowser(fixture, other, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Tall };
        _ = browser.Handle(0x2E0, Dpi, (nint)(&bounds));
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        void Record() => trace.Add(SendMessage(list, Count, 0, 0).ToString());
        trace.Add(browser.Key(click).ToString());
        Record();
        var next = click with { Data = (SendMessage(list, Height, 0, 0) << Bits) | (IconStart - 1) };
        _ = browser.Key(next);
        Record();
        _ = browser.Key(next with { Message = Double });
        Record();
        var space = click with { Message = 0x100, Word = ' ', Data = 0 };
        _ = browser.Key(space);
        Record();
        _ = browser.Key(space with { Data = Repeat });
        Record();
        _ = browser.Key(space);
        Record();
        trace.Add(browser.Key(space with { Window = frame }).ToString());
        trace.Add(browser.Key(click with { Message = Double, Data = IconStart }).ToString());
        _ = browser.Key(click with { Data = Tall << Bits });
        Record();
        ExerciseChecks(browser, other, click, trace);
        trace.Add(browser.Key(click with { Data = IconStart }).ToString());
        _ = SendMessage(frame, Up, 0, 0);
        Record();
        browser.Activate(FilePart.Checks);
        Record();
        return trace;
    }

    /// <summary>Paints selected and unselected rows at each density and checks the second window.</summary>
    /// <param name="browser">Window with check boxes enabled.</param>
    /// <param name="other">Independent default window.</param>
    /// <param name="click">First row click.</param>
    /// <param name="trace">Results.</param>
    private static void ExerciseChecks(Desktop.ExplorerWindow browser, Desktop.ExplorerWindow other, in NativeMessage click, List<string> trace)
    {
        const uint Count = 0x190;
        const int Views = 9;
        var list = GetDlgItem(other.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        trace.Add(other.Key(click with { Window = list }).ToString());
        _ = SendMessage(other.Window, 0x202, 0, 0);
        trace.Add(SendMessage(list, Count, 0, 0).ToString());
        _ = browser.Key(click);
        _ = UpdateWindow(GetDlgItem(browser.Window, (int)FilePart.Checks));
        for (var index = 0; index < Views; index++)
        {
            browser.Activate(FilePart.View);
            var active = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = InvalidateRect(active, 0, 0);
            _ = UpdateWindow(active);
        }

        _ = browser.Key(click);
        trace.Add(SendMessage(click.Window, Count, 0, 0).ToString());
    }
}
