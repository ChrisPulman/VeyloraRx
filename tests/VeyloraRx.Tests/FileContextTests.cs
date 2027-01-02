// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises Windows context messages against virtual lists on the isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks group replacement, disabled actions and filtered selections on both surfaces.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SelectVisibleGroups()
    {
        var trace = await SessionTrace(TraceGroupSelection);
        await Assert.That(trace).IsEqualTo("0111|0111|1000|1000|1000|0110|0011|11|11|00|11|00|11|True");
    }

    /// <summary>Invokes only edit prompts and injected clipboard or shell boundaries.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FileContextWorkflows()
    {
        var trace = await SessionTrace(TraceFileMenuCommands);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Changing the native selection or choosing a disabled or absent action must cancel the command.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FileContextRevalidatesMarks()
    {
        var trace = await SessionTrace(TraceChangingMarks);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Tests the keyboard anchor, batch preservation, retargeting and background clicks.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FileContextBrowser()
    {
        var trace = await SessionTrace(ExerciseBrowserPopup);
        await Assert.That(trace).IsEqualTo("True|2|2|0|True|True|True|0");
    }

    /// <summary>Tests compact handoff and stale menu rejection.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FileContextCompact()
    {
        var trace = await SessionTrace(ExerciseCompactPopup);
        await Assert.That(trace).IsEqualTo("0|2|0|True|True|1");
    }

    /// <summary>Rejects stale commands on lock, emergency recovery, shutdown and nested menu dispatch.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FileContextRecovery()
    {
        var trace = await SessionTrace(ExerciseMenuRecovery);
        await Assert.That(trace).IsEqualTo("0|revealed|0|0|0|0|1|0");
    }

    /// <summary>Reads native selection bits after each menu command.</summary>
    /// <returns>One bit per visible row, in display order.</returns>
    private static List<string> TraceGroupSelection()
    {
        const int Total = 4;
        const int BravoIndex = 2;
        const uint GetSelected = 0x187;
        const string Filter = ".txt";
        using var fixture = new FilesFixture();
        File.WriteAllText(Path.Join(fixture.Data, "Bravo.TXT"), BatchContents);
        File.WriteAllText(Path.Join(fixture.Data, "Charlie.bin"), BatchContents);
        var trace = new List<string>();
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, Total);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var owner = browser.Window;
        var visible = Total;
        void Choose(int command)
        {
            fixture.Popup = (_, _, _, _) => command;
            _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
            var bits = new char[visible];
            for (var index = 0; index < visible; index++)
            {
                bits[index] = SendMessage(list, GetSelected, (nuint)index, 0) > 0 ? '1' : '0';
            }

            trace.Add(new(bits));
        }

        Choose(Desktop.MarkFiles);
        Choose(Desktop.MarkType);
        Choose(Desktop.MarkFolders);
        Choose(Desktop.MarkSize);
        Choose(Desktop.MarkType);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        Choose(Desktop.MarkType);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, BravoIndex);
        Choose(Desktop.MarkSize);
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(Total);
        fixture.Model.State.SetQuery(Filter);
        visible = InitialFileCount;
        fixture.Wait(visible);
        owner = host.Panel;
        list = fixture.List;
        Choose(Desktop.MarkFiles);
        Choose(Desktop.MarkFolders);
        Choose(Desktop.MarkNone);
        _ = SendMessage(list, SetBrowserSelection, 1, 0);
        Choose(Desktop.MarkType);
        Choose(Desktop.MarkNone);
        _ = SendMessage(list, SetBrowserSelection, 1, 0);
        Choose(Desktop.MarkAttributes);
        trace.Add((fixture.Model.State.Query == Filter && fixture.PropertyRequests.Count == 0).ToString());
        return trace;
    }

    /// <summary>Verifies the launcher and standalone dispatch without changing any source files.</summary>
    /// <returns>Observed effects.</returns>
    private static List<string> TraceFileMenuCommands()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var trace = new List<string>();
        fixture.Open();
        void Show(int command)
        {
            host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            fixture.Popup = (_, _, _, _) => command;
            _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, MenuPoint(fixture.List, 1));
        }

        Show((int)FilePart.Paste);
        trace.Add((fixture.FileReads.Count == 1).ToString());
        Show((int)FilePart.Copy);
        trace.Add((fixture.FileWrites[0].Paths[0] == fixture.File).ToString());
        Show((int)FilePart.Cut);
        trace.Add((fixture.FileWrites.Count == 1 && File.Exists(fixture.File)).ToString());
        foreach (var part in new[] { FilePart.New, FilePart.NewText, FilePart.NewBitmap, FilePart.Zip, FilePart.Rename })
        {
            Show((int)part);
            trace.Add((fixture.Count == 1 && host.ResultAt(0).Title.Length > 0).ToString());
        }

        Show((int)FilePart.OpenWith);
        trace.Add((fixture.OpenWithRequests[0].Path == fixture.File).ToString());
        fixture.Open(InitialFileCount);
        Show(Desktop.OpenItem);
        trace.Add((fixture.Launches[0] == fixture.File).ToString());
        fixture.Open(InitialFileCount);
        Show((int)FilePart.Windows);
        FinishExplorer(fixture);
        trace.Add((fixture.Model.State.Page == ShellPage.Closed).ToString());
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Copy;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, MenuPoint(list, 1));
        trace.Add((fixture.FileWrites[^1].Owner == browser.Window).ToString());
        fixture.Popup = static (_, _, _, _) => Desktop.OpenItem;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, MenuPoint(list, 0));
        WaitBrowser(fixture, browser, 0);
        trace.Add((browser.Directory == fixture.Child).ToString());
        return trace;
    }

    /// <summary>Exercises nested menu message delivery and native command state.</summary>
    /// <returns>Observed effects.</returns>
    private static List<string> TraceChangingMarks()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        var list = fixture.List;
        var trace = new List<string>();
        void Show() => _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)list, -1);
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add((GetMenuState(menu, (uint)FilePart.Cut, 0) == uint.MaxValue).ToString());
            return (int)FilePart.Cut;
        };
        Show();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(list, SetBrowserSelection, 0, -1);
            _ = SendMessage(list, SetBrowserSelection, 1, 1);
            return (int)FilePart.Copy;
        };
        Show();
        trace.Add((fixture.FileWrites.Count == 0).ToString());
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(list, SetBrowserSelection, 1, -1);
            return (int)FilePart.Copy;
        };
        Show();
        trace.Add((fixture.FileWrites.Count == 0).ToString());
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add((GetMenuState(menu, (uint)FilePart.Rename, 0) != 0).ToString());
            return (int)FilePart.Rename;
        };
        Show();
        trace.Add((fixture.Count == InitialFileCount).ToString());
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Copy;
        Show();
        trace.Add(fixture.FileWrites[0].Paths.SequenceEqual([fixture.Child, fixture.File]).ToString());
        fixture.FailLaunch = true;
        fixture.Popup = static (_, _, _, _) => Desktop.OpenItem;
        _ = SendMessage(list, SetBrowserSelection, 0, 0);
        Show();
        trace.Add((fixture.Model.State.Page == ShellPage.Notifications).ToString());
        return trace;
    }

    /// <summary>Simulates Windows dispatching notifications inside the synchronous tracking call.</summary>
    /// <returns>Observed property requests and recovery mode.</returns>
    private static List<string> ExerciseMenuRecovery()
    {
        const uint SessionChange = 0x02B1;
        const int SessionLock = 7;
        using var signal = new ManualResetEvent(false);
        using var fixture = new FilesFixture(reveal: signal);
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var trace = new List<string>();
        void Show()
        {
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            trace.Add(fixture.PropertyRequests.Count.ToString());
        }

        fixture.Popup = static (_, _, _, _) => (int)FilePart.Properties;
        _ = signal.Set();
        Show();
        trace.Add(Call(host, StatusCommand));
        fixture.Popup = (_, _, _, _) =>
        {
            _ = signal.Set();
            return (int)FilePart.Properties;
        };
        Show();
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(host.Bar, SessionChange, SessionLock, 0);
            return (int)FilePart.Properties;
        };
        Show();
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
            _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
            return (int)FilePart.Properties;
        };
        Show();
        fixture.Popup = (_, _, _, _) =>
        {
            fixture.Popup = static (_, _, _, _) => (int)FilePart.Properties;
            Show();
            return (int)FilePart.Properties;
        };
        Show();
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(host.Bar, 0x0010, 0, 0);
            return (int)FilePart.CopyPath;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add(fixture.PathWrites.Count.ToString());
        return trace;
    }

    /// <summary>Maps a row centre to the packed screen coordinates used by WM_CONTEXTMENU.</summary>
    /// <param name="list">Visible list.</param>
    /// <param name="row">Row or empty space.</param>
    /// <returns>Packed screen position.</returns>
    private static nint MenuPoint(nint list, int row)
    {
        const int CoordinateBits = 32;
        const int WordBits = 16;
        const uint ItemHeight = 0x1A1;
        var height = (int)SendMessage(list, ItemHeight, 0, 0);
        var point = ((long)((row * height) + (height >> 1)) << CoordinateBits) | 1L;
        _ = MapWindowPoints(list, 0, ref point, 1);
        return (ushort)point | ((int)(point >> CoordinateBits) << WordBits);
    }

    /// <summary>Invokes real native menu creation with a deterministic selection callback.</summary>
    /// <returns>Observed menu and selection states.</returns>
    private static List<string> ExerciseBrowserPopup()
    {
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        void Show(nint data) => _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, data);
        Show(-1);
        WaitBrowser(fixture, browser, InitialFileCount);
        var trace = new List<string>();
        fixture.Popup = (menu, x, y, owner) =>
        {
            _ = GetWindowRect(list, out var rect);
            trace.Add((menu != 0 && owner == browser.Window && x >= rect.Left && y >= rect.Top && y < rect.Bottom).ToString());
            return Desktop.MarkAll;
        };
        Show(-1);
        trace.Add(SendMessage(list, SelectedFileCount, 0, 0).ToString());
        fixture.Popup = static (_, _, _, _) => 0;
        Show(MenuPoint(list, 1));
        trace.Add(SendMessage(list, SelectedFileCount, 0, 0).ToString());
        Show(MenuPoint(list, InitialFileCount));
        trace.Add(SendMessage(list, SelectedFileCount, 0, 0).ToString());
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Properties;
        Show(MenuPoint(list, 1));
        trace.Add((fixture.PropertyRequests[0].Path == fixture.File).ToString());
        fixture.Popup = static (_, _, _, _) => (int)FilePart.CopyPath;
        Show(MenuPoint(list, 0));
        trace.Add(fixture.PathWrites[0].Text.Contains(fixture.Child, StringComparison.Ordinal).ToString());
        browser.Activate(FilePart.New);
        Show(-1);
        trace.Add((fixture.PathWrites.Count == 1).ToString());
        browser.Visit(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        fixture.Popup = (_, _, _, _) =>
        {
            browser.Visit(fixture.Child);
            WaitBrowser(fixture, browser, 0);
            return (int)FilePart.Properties;
        };
        Show(-1);
        fixture.Popup = (_, _, _, _) =>
        {
            _ = SendMessage(browser.Window, 0x0010, 0, 0);
            return (int)FilePart.CopyPath;
        };
        Show(-1);
        trace.Add(((fixture.PropertyRequests.Count + fixture.PathWrites.Count) - InitialFileCount).ToString());
        return trace;
    }

    /// <summary>Verifies command routing across page transitions and nested message processing.</summary>
    /// <returns>Observed handoffs.</returns>
    private static List<string> ExerciseCompactPopup()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        void Show() => _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
        fixture.Open();
        host.Navigate(fixture.Data);
        Show();
        fixture.Wait(InitialFileCount);
        fixture.Popup = static (_, _, _, _) => Desktop.MarkNone;
        Show();
        var trace = new List<string> { SendMessage(fixture.List, SelectedFileCount, 0, 0).ToString() };
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Invert;
        Show();
        trace.Add(SendMessage(fixture.List, SelectedFileCount, 0, 0).ToString());
        fixture.FailPopup = true;
        Show();
        fixture.FailPopup = false;
        fixture.Popup = (_, _, _, _) =>
        {
            host.Navigate(string.Empty);
            fixture.Wait(1, fixture.Data);
            return (int)FilePart.CopyPath;
        };
        Show();
        trace.Add(fixture.PathWrites.Count.ToString());
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Popup = static (_, _, _, _) => (int)FilePart.CopyPath;
        Show();
        trace.Add(fixture.PathWrites[0].Text.Contains(fixture.Child, StringComparison.Ordinal).ToString());
        fixture.Open(InitialFileCount);
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Properties;
        Show();
        trace.Add((fixture.PropertyRequests[0].Path == fixture.Child).ToString());
        fixture.Model.State.Open(ShellPage.Search);
        Show();
        fixture.Open(InitialFileCount);
        host.FileToolbar(Desktop.FilesButton);
        Show();
        trace.Add(fixture.PropertyRequests.Count.ToString());
        return trace;
    }
}
