// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks file offers from indexed results on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Offers exact indexed files but never the drive picker, an edit or a stale projection.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task IndexedIconDrag()
    {
        var trace = await SessionTrace(DragIndexedFiles);
        await Assert.That(trace).IsEqualTo("False|True|True|True|True|True|True|False|True");
    }

    /// <summary>Uses the shared catalogue and intercepts the native drag loop.</summary>
    /// <returns>Gesture handling, source identity, cancellation and clipboard isolation.</returns>
    private static List<string> DragIndexedFiles()
    {
        const uint Down = 0x201;
        const uint Move = 0x200;
        const uint Mark = 0x185;
        const int Link = 13;
        const int Far = 4096;
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Join(root.Path, "volume")).FullName;
        var first = Path.Join(volume, "DragOne.txt");
        var second = Path.Join(volume, "DragTwo.txt");
        File.WriteAllText(first, string.Empty);
        File.WriteAllText(second, string.Empty);
        var catalog = new DriveCatalog(Path.Join(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
        var offers = new List<(string[] Paths, bool Link)>();
        using var fixture = new FilesFixture(catalog, drag: (paths, link, _) =>
        {
            offers.Add((paths, link));
            return "Accepted";
        });
        using var browser = fixture.Host.OpenExplorer(string.Empty);
        WaitBrowser(fixture, browser, 1);
        var frame = browser.Window;
        var list = GetDlgItem(frame, Desktop.FolderList);
        var edit = GetDlgItem(frame, BrowserSearch);
        var press = new NativeMessage { Window = list, Message = Down, Word = 1, Data = 1 };
        var trace = new List<string> { browser.Key(press).ToString() };
        _ = SetWindowText(edit, "Drag");
        WaitBrowser(fixture, browser, InitialFileCount);
        _ = SendMessage(list, Mark, 1, -1);
        trace.Add(browser.Key(press).ToString());
        _ = SendMessage(frame, Move, 1, Far);
        trace.Add((offers[0].Paths is [var a, var b] && a != b && offers[0].Paths.Contains(first) && offers[0].Paths.Contains(second) && !offers[0].Link).ToString());
        trace.Add(browser.Key(press with { Word = Link }).ToString());
        _ = SendMessage(frame, Move, 1, Far);
        trace.Add((offers[1].Link && offers[1].Paths.SequenceEqual(offers[0].Paths)).ToString());
        trace.Add(browser.Key(press).ToString());
        _ = SetWindowText(edit, "DragTwo");
        _ = SendMessage(frame, Move, 1, Far);
        WaitBrowser(fixture, browser, 1);
        trace.Add((offers.Count == InitialFileCount).ToString());
        browser.Activate(FilePart.Address);
        trace.Add(browser.Key(press).ToString());
        trace.Add((fixture.FileWrites.Count == 0 && fixture.FileReads.Count == 0).ToString());
        fixture.StopIndex();
        return trace;
    }
}
