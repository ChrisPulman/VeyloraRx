// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises outbound file gestures on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Confirms the drag threshold, cancellation and normal list selection.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserIconDrag()
    {
        var trace = await SessionTrace(DragIcons);
        await Assert.That(trace).IsEqualTo("False|False|False|False|False|True|1|0|1|2|2|2|2");
    }

    /// <summary>Requests a shortcut drag while preserving the selected batch.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserShortcutDrag()
    {
        var trace = await SessionTrace(DragShortcut);
        await Assert.That(trace).IsEqualTo("False|False|True|2|True|2|False|True");
    }

    /// <summary>Checks native context clicks and destination-choice drags from the same icon.</summary>
    /// <returns>Assertions on the isolated list and frame.</returns>
    [Test]
    public async Task RightButtonIconDrag()
    {
        var trace = await SessionTrace(DragWithRightButton);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Reentrant recovery and lock messages veto a drop even after event reset.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task InterruptModalDrag()
    {
        var trace = await SessionTrace(static () =>
        {
            const uint SessionChange = 0x02B1;
            const int SessionLock = 7;
            const int Far = 4096;
            const int Cancelled = 0x40101;
            var results = new List<string>();
            using var signal = new ManualResetEvent(false);
            nint bar = 0;
            var count = 0;
            using var fixture = new FilesFixture(reveal: signal, drag: (_, _, source) =>
            {
                results.Add((source.QueryContinueDrag(0, 1) == 0).ToString());
                const int Pending = 2;
                count++;
                switch (count)
                {
                    case 1:
                    {
                        _ = signal.Set();
                        _ = SendMessage(bar, Desktop.RevealMessage, 0, 0);
                        results.Add((!signal.WaitOne(0)).ToString());
                        break;
                    }

                    case Pending:
                    {
                        _ = signal.Set();
                        break;
                    }

                    default:
                    {
                        _ = SendMessage(bar, SessionChange, SessionLock, 0);
                        break;
                    }
                }

                results.Add((source.QueryContinueDrag(0, 0) == Cancelled).ToString());
                return "Drag cancelled";
            });
            bar = fixture.Host.Bar;
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            const int Attempts = 3;
            for (var i = 0; i < Attempts; i++)
            {
                _ = browser.Key(new() { Window = list, Message = 0x201, Word = 1, Data = 1 });
                _ = SendMessage(browser.Window, 0x200, 1, Far);
            }

            return results;
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Closing the source inside the modal loop must not repaint a destroyed frame.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CloseDuringDrag()
    {
        var trace = await SessionTrace(static () =>
        {
            const uint Mark = 0x185;
            const uint Down = 0x201;
            const uint Move = 0x200;
            Desktop.ExplorerWindow? target = null;
            string[] sent = [];
            var cancelled = false;
            var nested = false;
            using var fixture = new FilesFixture(drag: (paths, _, source) =>
            {
                sent = paths;
                nested = target!.Key(new() { Window = GetDlgItem(target.Window, Desktop.FolderList), Message = Down, Word = 1, Data = 1 });
                target.Dispose();
                cancelled = source.QueryContinueDrag(0, 0) == 0x40101;
                return "Closed";
            });
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            target = browser;
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, Mark, 0, -1);
            _ = browser.Key(new() { Window = list, Message = Down, Word = 1, Data = 1 });
            _ = SendMessage(browser.Window, Move, 1, -1);
            return
            [
                cancelled.ToString(),
                nested.ToString(),
                (sent is [var folder] && folder == fixture.Child).ToString(),
                fixture.FileWrites.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ];
        });
        await Assert.That(trace).IsEqualTo("True|False|True|0");
    }

    /// <summary>Tracks the captured frame through clicks, opposite buttons and recovery.</summary>
    /// <returns>Menu, selection and modal loop observations.</returns>
    private static List<string> DragWithRightButton()
    {
        const uint Right = 2;
        const uint RightUp = 0x205;
        const uint LeftUp = 0x202;
        const uint Move = 0x200;
        const int Far = 4096;
        const int Cancelled = 0x40101;
        var calls = 0;
        var menus = 0;
        var trace = new List<string>();
        using var signal = new ManualResetEvent(false);
        using var fixture = new FilesFixture(reveal: signal, drag: (paths, link, source) =>
        {
            calls++;
            trace.Add((paths.Length == InitialFileCount && !link && source.RightButton && source.QueryContinueDrag(0, Right) == 0).ToString());
            _ = signal.Set();
            trace.Add((source.QueryContinueDrag(0, 0) == Cancelled).ToString());
            return "Drag cancelled";
        });
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var frame = browser.Window;
        var list = GetDlgItem(frame, Desktop.FolderList);
        var press = new NativeMessage { Window = list, Message = 0x204, Word = Right, Data = 1 };
        fixture.Popup = (_, _, _, owner) =>
        {
            menus++;
            trace.Add((owner == frame && SendMessage(list, SelectedFileCount, 0, 0) == InitialFileCount).ToString());
            return 0;
        };
        browser.Activate(FilePart.Checks);
        trace.Add((!browser.Key(press)).ToString());
        browser.Activate(FilePart.Checks);
        trace.Add((!browser.Key(press with { Word = 1 })).ToString());
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        trace.Add(browser.Key(press).ToString());
        _ = SendMessage(frame, RightUp, 0, 0);
        _ = browser.Key(press);
        _ = SendMessage(frame, LeftUp, Right, 0);
        _ = browser.Key(press with { Message = 0x201, Word = 1 });
        _ = SendMessage(frame, RightUp, 1, 0);
        _ = browser.Key(press);
        _ = SendMessage(frame, Move, 1, Far);
        trace.Add((menus == 1 && calls == 0).ToString());
        _ = browser.Key(press);
        _ = SendMessage(frame, Move, Right, Far);
        trace.Add((menus == 1 && calls == 1 && !signal.WaitOne(0) && fixture.FileWrites.Count == 0).ToString());
        return trace;
    }

    /// <summary>Captures copy and shortcut gestures using a private Explorer.</summary>
    /// <returns>Ordered selection and gesture observations.</returns>
    private static List<string> DragShortcut()
    {
        const uint Down = 0x201;
        const uint Move = 0x200;
        const uint Mark = 0x185;
        const uint Selected = 0x190;
        const int ShiftClick = 5;
        const int ControlClick = 9;
        const int ShortcutClick = 13;
        const int Bits = 16;
        const int High = 32;
        const int Far = 4096;
        var offers = new List<(int Count, bool Link)>();
        using var fixture = new FilesFixture(drag: (paths, link, _) =>
        {
            offers.Add((paths.Length, link));
            return "Accepted";
        });
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var frame = browser.Window;
        var list = GetDlgItem(frame, Desktop.FolderList);
        var press = new NativeMessage { Window = list, Message = Down, Word = ShortcutClick, Data = (1 << Bits) | 1 };
        _ = SendMessage(list, Mark, 1, -1);
        var trace = new List<string>
        {
            browser.Key(press with { Word = ShiftClick }).ToString(),
            browser.Key(press with { Word = ControlClick }).ToString(),
            browser.Key(press).ToString(),
            SendMessage(list, Selected, 0, 0).ToString(),
        };
        var origin = RowPoint(browser, 0);
        var point = (nint)(((origin >> High) << Bits) | (ushort)origin);
        _ = SendMessage(frame, Move, 1, point + Far);
        trace.Add(offers[0].Link.ToString());
        trace.Add(offers[0].Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = browser.Key(press with { Word = 1 });
        _ = SendMessage(frame, Move, 1, point + Far);
        trace.Add(offers[1].Link.ToString());
        fixture.AltDown = true;
        _ = browser.Key(press with { Word = 1 });
        fixture.AltDown = false;
        _ = SendMessage(frame, Move, 1, point + Far);
        trace.Add(offers[^1].Link.ToString());
        return trace;
    }

    /// <summary>Captures a batch from the list and substitutes only the modal drag loop.</summary>
    /// <returns>Observed message handling and selection counts.</returns>
    private static List<string> DragIcons()
    {
        const int ShiftClick = 5;
        const uint Down = 0x201;
        const uint Move = 0x200;
        const uint Up = 0x202;
        const uint Selected = 0x190;
        const uint Mark = 0x185;
        const int Far = 4096;
        const int Bits = 16;
        const int High = 32;
        var calls = 0;
        using var fixture = new FilesFixture(drag: (paths, link, _) =>
        {
            calls += paths.Length == InitialFileCount && !link ? 1 : -1;
            return "Accepted";
        });
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var frame = browser.Window;
        var list = GetDlgItem(frame, Desktop.FolderList);
        var press = new NativeMessage { Window = list, Message = Down, Word = 1, Data = (1 << Bits) | 1 };
        var trace = new List<string>
        {
            browser.Key(press with { Window = frame }).ToString(),
            browser.Key(press with { Word = ShiftClick }).ToString(),
            browser.Key(press with { Data = Far }).ToString(),
            browser.Key(press with { Data = Far << Bits }).ToString(),
            browser.Key(press with { Message = 0x203 }).ToString(),
            browser.Key(press).ToString(),
        };
        _ = SendMessage(frame, Up, 0, 0);
        trace.Add(SendMessage(list, Selected, 0, 0).ToString());
        _ = SendMessage(list, Mark, 1, -1);
        _ = browser.Key(press);
        var origin = RowPoint(browser, 0);
        var point = (nint)(((origin >> High) << Bits) | (ushort)origin);
        _ = SendMessage(frame, Move, 1, point);
        trace.Add(calls.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = SendMessage(frame, Move, 1, point + Far);
        trace.Add(calls.ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add(SendMessage(list, Selected, 0, 0).ToString());
        _ = browser.Key(press);
        _ = SendMessage(frame, Move, 1, point + (Far << Bits));
        trace.Add(calls.ToString(System.Globalization.CultureInfo.InvariantCulture));
        CancelIconDrags(browser, press, trace, () => calls);
        return trace;
    }

    /// <summary>Checks cancellation before threshold and blocked gestures during navigation.</summary>
    /// <param name="browser">Private Explorer.</param>
    /// <param name="press">Icon press.</param>
    /// <param name="trace">Ordered results.</param>
    /// <param name="count">Number of modal loops.</param>
    private static void CancelIconDrags(Desktop.ExplorerWindow browser, in NativeMessage press, List<string> trace, Func<int> count)
    {
        const uint Move = 0x200;
        var frame = browser.Window;
        _ = browser.Key(press);
        _ = SendMessage(frame, Move, 0, 0);
        _ = browser.Key(press);
        _ = SendMessage(frame, 0x001F, 0, 0);
        _ = browser.Key(press);
        _ = ReleaseCapture();
        _ = SendMessage(frame, Move, 1, 0);
        trace.Add(count().ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = browser.Key(press);
        browser.Activate(FilePart.Refresh);
        _ = SendMessage(frame, Move, 1, 0);
        trace.Add(browser.Key(press) ? "unexpected" : count().ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
