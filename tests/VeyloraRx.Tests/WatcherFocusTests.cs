// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks the native list cursor and range anchor after folder updates.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Moves the caret and anchor with their original files when a watcher inserts a row.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WatcherPreservesCaretAndAnchor()
    {
        var trace = await SessionTrace(CheckWatcherFocus);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Confirms the first visible file survives insertion above a scrolled viewport.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WatcherPreservesScrolledFile()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Files = 100;
            const int Top = 30;
            const uint SetTop = 0x197;
            const uint GetTop = 0x18E;
            using var fixture = new FilesFixture();
            for (var i = 0; i < Files; i++)
            {
                File.WriteAllText(Path.Join(fixture.Child, $"scan-{i:D3}.txt"), string.Empty);
            }

            using var browser = fixture.Host.OpenExplorer(fixture.Child);
            WaitBrowser(fixture, browser, Files);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, SetTop, Top, 0);
            var scrolled = SendMessage(list, GetTop, 0, 0) == Top;
            File.WriteAllText(Path.Join(fixture.Child, "ahead.txt"), string.Empty);
            WaitBrowser(fixture, browser, Files + 1);
            return [scrolled.ToString(), (SendMessage(list, GetTop, 0, 0) == Top + 1).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Checks filtered anchors and leaves explicit order changes in charge of scrolling.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ScrolledFileFallback()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        await File.WriteAllTextAsync(Path.Join(root.Path, "left.txt"), string.Empty, token);
        await File.WriteAllTextAsync(Path.Join(root.Path, "right.txt"), string.Empty, token);
        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var previous = new FolderView(snapshot, string.Empty, token);
        var filtered = new FolderView(snapshot, "left", token);
        var reverse = new FolderView(snapshot.Reorder(FolderOrder.Name, true, token), string.Empty, token);
        var bySize = new FolderView(snapshot.Reorder(FolderOrder.Size, false, token), string.Empty, token);
        await Assert.That(filtered.ScrollAnchor(previous, 1, [])).IsEqualTo(0);
        await Assert.That(reverse.ScrollAnchor(previous, 1, [])).IsEqualTo(-1);
        await Assert.That(bySize.ScrollAnchor(previous, 1, [])).IsEqualTo(-1);
        await Assert.That(previous.ScrollAnchor(filtered, 0, [])).IsEqualTo(0);
    }

    /// <summary>Uses a test-owned folder and a native list on a private desktop.</summary>
    /// <returns>The retained selection, caret, anchor and checkbox observations.</returns>
    private static List<string> CheckWatcherFocus()
    {
        const int Initial = 3;
        const int Updated = 4;
        const int CaretBefore = 1;
        const int AnchorBefore = 2;
        const int CaretAfter = 2;
        const int AnchorAfter = 3;
        const uint SetAnchor = 0x19C;
        const uint GetAnchor = 0x19D;
        const uint SetCaret = 0x19E;
        const uint GetCaret = 0x19F;
        const uint IsSelected = 0x187;
        using var fixture = new FilesFixture();
        File.WriteAllText(Path.Join(fixture.Child, "bravo.txt"), string.Empty);
        File.WriteAllText(Path.Join(fixture.Child, "delta.txt"), string.Empty);
        File.WriteAllText(Path.Join(fixture.Child, "foxtrot.txt"), string.Empty);
        using var browser = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, browser, Initial);
        browser.Activate(FilePart.Checks);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 0);
        _ = SendMessage(list, SetBrowserSelection, 1, AnchorBefore);
        _ = SendMessage(list, SetAnchor, AnchorBefore, 0);
        _ = SendMessage(list, SetCaret, CaretBefore, 0);
        var trace = new List<string> { (SendMessage(list, GetCaret, 0, 0) == CaretBefore).ToString(), (SendMessage(list, GetAnchor, 0, 0) == AnchorBefore).ToString() };
        File.WriteAllText(Path.Join(fixture.Child, "alpha.txt"), string.Empty);
        WaitBrowser(fixture, browser, Updated);
        trace.Add((SendMessage(list, GetCaret, 0, 0) == CaretAfter).ToString());
        trace.Add((SendMessage(list, GetAnchor, 0, 0) == AnchorAfter).ToString());
        trace.Add((SendMessage(list, IsSelected, 1, 0) == 1 && SendMessage(list, IsSelected, AnchorAfter, 0) == 1).ToString());
        trace.Add((SendMessage(list, IsSelected, 0, 0) == 0 && SendMessage(list, IsSelected, CaretAfter, 0) == 0).ToString());
        trace.Add(browser.Key(new() { Window = list, Message = 0x100, Word = ' ' }).ToString());
        trace.Add((SendMessage(list, IsSelected, CaretAfter, 0) == 1 && SendMessage(list, SelectedFileCount, 0, 0) == Initial).ToString());
        return trace;
    }
}
