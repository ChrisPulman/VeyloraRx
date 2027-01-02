// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks Explorer view shortcuts on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks view selection, repeat handling and shortcut isolation.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerViewShortcuts()
    {
        var trace = await SessionTrace(CheckExplorerViewShortcuts);
        await Assert.That(trace).IsEqualTo("True:34:38|True:38:38|True:74:38|True:62:38|True:62:38|True:56:38|False:56:38|False:56:38|False:56:38|True|True|56:38");
    }

    /// <summary>Checks warmed menu, gesture and catalogue lookups on the calling thread.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerViewLookupsDoNotAllocate()
    {
        const int Iterations = 10_000;
        const string Page = "taskbar";
        var view = ExplorerRows.FromKey('6')!;
        await Assert.That(view.Menu).IsEqualTo("&Details\tCtrl+Shift+6");
        await Assert.That(Controls.SystemControls.IsSettingsPage(Page)).IsTrue();
        var matches = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            var rows = ExplorerRows.FromCommand(view.Command);
            if (rows.Next.Previous == ExplorerRows.FromKey(rows.Menu[^1]) && Controls.SystemControls.IsSettingsPage(Page))
            {
                matches++;
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matches).IsEqualTo(Iterations);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Pairs pane visibility with its native menu and preserves reserved combinations.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerViewPaneGesture()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Repeat = 1 << 30;
            using var fixture = new FilesFixture { ShiftDown = true };
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var key = new NativeMessage { Window = list, Message = 0x104, Word = 'P' };
            var visible = new List<string>();
            fixture.Popup = (menu, _, _, _) =>
            {
                visible.Add(Checked(menu, (int)FilePart.Details).ToString());
                return 0;
            };
            void Inspect() => _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);

            Inspect();
            visible.Add(browser.Key(key).ToString());
            visible.Add(browser.Key(key with { Data = Repeat }).ToString());
            Inspect();
            visible.Add(browser.Key(key with { Word = 'D' }).ToString());
            fixture.WindowsDown = true;
            visible.Add(browser.Key(key).ToString());
            fixture.WindowsDown = false;
            fixture.ControlDown = true;
            visible.Add(browser.Key(key with { Word = SubmitKey }).ToString());
            fixture.ControlDown = false;
            visible.Add(browser.Key(key with { Window = GetDlgItem(browser.Window, BrowserSearch) }).ToString());
            Inspect();
            return visible;
        });
        await Assert.That(trace).IsEqualTo("True|True|True|False|False|False|False|True|True");
    }

    /// <summary>Checks preview and details exclusivity across the shortcut and native menu.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerPreviewPaneGesture()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Repeat = 1 << 30;
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var key = new NativeMessage { Window = list, Message = 0x104, Word = 'P' };
            var states = new List<string>();
            var command = 0;
            fixture.Popup = (menu, _, _, _) =>
            {
                states.Add($"{Checked(menu, (int)FilePart.Details)}/{Checked(menu, (int)FilePart.Preview)}");
                return command;
            };
            void Inspect() => _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);

            const int DownArrow = 0x28;
            const int Escape = 0x1B;
            ReadOnlySpan<int> unassigned = [Escape, DownArrow, 'A', 'O', 'Q'];
            var consumed = false;
            foreach (var code in unassigned)
            {
                consumed |= browser.Key(key with { Word = (nuint)code });
            }

            states.Add(consumed.ToString());
            Inspect();
            _ = browser.Key(key);
            _ = browser.Key(key with { Data = Repeat });
            command = (int)FilePart.Preview;
            Inspect();
            Inspect();
            command = (int)FilePart.Details;
            Inspect();
            command = 0;
            Inspect();
            return states;
        });
        await Assert.That(trace).IsEqualTo("False|True/False|False/True|False/False|False/True|True/False");
    }

    /// <summary>Routes modified digits to two independent Explorer windows.</summary>
    /// <returns>View, pass-through and tab selection observations.</returns>
    private static unsafe List<string> CheckExplorerViewShortcuts()
    {
        const int DefaultDpi = 96;
        const int Width = 1400;
        const int Height = 800;
        const int Repeat = 1 << 30;
        const uint KeyDown = 0x100;
        const uint SystemKeyDown = 0x104;
        const uint GetHeight = 0x1A1;
        const uint DpiChanged = 0x2E0;
        using var fixture = new FilesFixture { ControlDown = true, ShiftDown = true };
        var host = fixture.Host;
        using var first = host.OpenExplorer(fixture.Data, [fixture.Child]);
        using var second = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = first.Handle(DpiChanged, DefaultDpi, (nint)(&bounds));
        _ = second.Handle(DpiChanged, DefaultDpi, (nint)(&bounds));
        var list = GetDlgItem(first.Window, Desktop.FolderList);
        var otherList = GetDlgItem(second.Window, Desktop.FolderList);
        bool Press(int key, int data = 0, uint message = KeyDown) =>
            host.RouteKey(new() { Window = list, Message = message, Word = (nuint)key, Data = data }, out _);
        nint RowHeight(nint target) => SendMessage(target, GetHeight, 0, 0);

        string View(bool consumed)
        {
            list = GetDlgItem(first.Window, Desktop.FolderList);
            return $"{consumed}:{RowHeight(list)}:{RowHeight(otherList)}";
        }

        List<string> trace = [View(Press('5')), View(Press('6')), View(Press('7')), View(Press('8')), View(Press('5', Repeat)), View(Press('4')), View(Press('9'))];
        fixture.WindowsDown = true;
        trace.Add(View(Press('5')));
        fixture.WindowsDown = false;
        trace.Add(View(Press('5', message: SystemKeyDown)));
        fixture.ShiftDown = false;
        trace.Add((Press('2') && first.Directory == fixture.Child).ToString());
        trace.Add((Press('1') && first.Directory == fixture.Data).ToString());
        trace.Add($"{RowHeight(list)}:{RowHeight(otherList)}");
        return trace;
    }
}
