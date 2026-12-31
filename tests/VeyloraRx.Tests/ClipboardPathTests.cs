// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks bounded clipboard text and list selection on both file surfaces.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks explicit file copying, private moves and local paste when Windows is busy.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task FileClipboardRouting()
    {
        var trace = await SessionTrace(CheckFileClipboard);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Tests the exact text representation, safety boundaries and drive search paths.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ClipboardPathFormat()
    {
        const int Limit = 1024;
        const int Characters = 524_287;
        const int Quotes = 2;
        const string First = @"C:\Data\Résultats 1.txt";
        const string Second = @"\\server\share\A folder";
        var view = new FolderView("Search", new Tile("File", "file", First), new Tile("Folder", "browse", Second));
        var paths = view.TransferPaths([1, 0], true);
        await Assert.That(Desktop.FormatPaths(paths)).IsEqualTo($"\"{Second}\"\r\n\"{First}\"");
        await Assert.That(view.TransferPaths([0])).IsEmpty();
        await Assert.That(Desktop.FormatPaths([])).IsEmpty();
        await Assert.That(Desktop.FormatPaths([First, "relative"])).IsEmpty();
        foreach (var invalid in "\"\r\n\0")
        {
            await Assert.That(Desktop.FormatPaths([First + invalid])).IsEmpty();
        }

        var many = new string[Limit + 1];
        Array.Fill(many, First);
        await Assert.That(Desktop.FormatPaths(many)).IsEmpty();
        await Assert.That(Desktop.FormatPaths(many[..Limit])).IsEqualTo(string.Join("\r\n", Array.ConvertAll(many[..Limit], static path => $"\"{path}\"")));
        var boundary = First.PadRight(Characters - Quotes, 'a');
        await Assert.That(Desktop.FormatPaths([boundary]).Length).IsEqualTo(Characters);
        await Assert.That(Desktop.FormatPaths([boundary, First])).IsEmpty();
    }

    /// <summary>Checks that a warmed full batch allocates only the final clipboard string.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task PathTextAllocation()
    {
        const int Limit = 1024;
        var paths = new string[Limit];
        Array.Fill(paths, @"C:\Workspace\Files\Résumé.txt");
        var expected = Desktop.FormatPaths(paths);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var sample = new string('x', expected.Length);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(sample);
        before = GC.GetAllocatedBytesForCurrentThread();
        var result = Desktop.FormatPaths(paths);
        var actual = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(result).IsEqualTo(expected);
        await Assert.That(actual).IsEqualTo(bytes);
    }

    /// <summary>Checks selection, repeat handling, pending navigation and text focus on a native list.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserClipboardPaths()
    {
        var trace = await SessionTrace(CheckBrowserPathCopy);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks the frozen compact actions and shared transfer independence.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CompactClipboardPaths()
    {
        var trace = await SessionTrace(CheckCompactPathCopy);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Requests clipboard text only from the active list.</summary>
    /// <returns>Isolated observations.</returns>
    private static List<string> CheckBrowserPathCopy()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'C' };
        var writes = fixture.PathWrites;
        var trace = new List<string> { (browser.Key(key) && writes.Count == 0).ToString() };
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.CopyPath, 0);
        trace.Add((writes[0] == (browser.Window, $"\"{fixture.Child}\"")).ToString());
        _ = browser.Key(key with { Word = 'A' });
        fixture.ShiftDown = true;
        trace.Add((browser.Key(key) && writes[^1].Text == $"\"{fixture.Child}\"\r\n\"{fixture.File}\"").ToString());
        trace.Add(browser.Key(key with { Data = Repeat }).ToString());
        trace.Add((!browser.Key(key with { Window = GetDlgItem(browser.Window, BrowserSearch) })).ToString());
        fixture.WindowsDown = true;
        trace.Add((!browser.Key(key)).ToString());
        fixture.WindowsDown = false;
        _ = browser.Key(key with { Word = 'A' });
        browser.Activate(FilePart.CopyPath);
        trace.Add((writes.Count == InitialFileCount).ToString());
        browser.Visit(fixture.Child);
        browser.Activate(FilePart.CopyPath);
        trace.Add((writes.Count == InitialFileCount).ToString());
        return trace;
    }

    /// <summary>Verifies a staged copy survives copying the text of a different selection.</summary>
    /// <returns>Isolated observations.</returns>
    private static List<string> CheckCompactPathCopy()
    {
        const int MenuOffset = 5;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(1);
        _ = CompactKey(fixture, 'C');
        _ = CompactKey(fixture, 'A');
        fixture.ShiftDown = true;
        var writes = fixture.PathWrites;
        var trace = new List<string> { CompactKey(fixture, 'C').ToString() };
        trace.Add((writes[0] == (host.Panel, $"\"{fixture.Child}\"\r\n\"{fixture.File}\"")).ToString());
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(fixture.Count - MenuOffset);
        trace.Add((writes.Count == InitialFileCount && writes[0] == writes[1] && !fixture.Model.State.IsOpen).ToString());
        fixture.ShiftDown = false;
        using var browser = host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, browser, 0);
        browser.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add(File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File))).ToString());
        fixture.Open(InitialFileCount);
        fixture.Model.State.Select(1);
        fixture.ShiftDown = true;
        fixture.ClipboardBusy = true;
        _ = CompactKey(fixture, 'C');
        trace.Add((writes[^1].Text == $"\"{fixture.File}\"").ToString());
        trace.Add((fixture.Model.State.Page == ShellPage.Notifications).ToString());
        return trace;
    }

    /// <summary>Uses the actual controls with an isolated file clipboard.</summary>
    /// <returns>Observed handoffs.</returns>
    private static List<string> CheckFileClipboard()
    {
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        var writes = fixture.FileWrites;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        browser.Activate(FilePart.Copy);
        var trace = new List<string> { (writes[0].Owner == browser.Window && writes[0].Paths.AsSpan().SequenceEqual([fixture.Child, fixture.File])).ToString() };
        browser.Activate(FilePart.Cut);
        trace.Add((writes.Count == 1).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        _ = CompactKey(fixture, 'A');
        _ = CompactKey(fixture, 'C');
        trace.Add((writes[1].Owner == host.Panel && writes[1].Paths.AsSpan().SequenceEqual(writes[0].Paths)).ToString());
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("copy-file");
        fixture.Wait(InitialFileCount);
        const int Requests = 3;
        trace.Add((writes.Count == Requests && writes[^1].Paths.AsSpan().SequenceEqual(writes[0].Paths)).ToString());
        SelectBrowserRow(browser, 1);
        fixture.ClipboardBusy = true;
        browser.Activate(FilePart.Copy);
        trace.Add((fixture.Model.Alerts.Count == 1 && writes[^1].Paths.AsSpan().SequenceEqual([fixture.File])).ToString());
        using var destination = host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, destination, 0);
        destination.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add(File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File))).ToString());
        return trace;
    }
}
