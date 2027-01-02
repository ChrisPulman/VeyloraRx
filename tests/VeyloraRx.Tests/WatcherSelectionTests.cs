// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks selection identity across background folder updates.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks the independent native selections in the compact and standalone list.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task WatcherPreservesSelectedNames()
    {
        var trace = await SessionTrace(ObserveWatcherSelection);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Preserves all members of a batch larger than the transfer limit.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task LargeWatcherSelection()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Count = 1025;
            using var fixture = new FilesFixture();
            var folder = fixture.Child;
            for (var index = 0; index < Count; index++)
            {
                File.WriteAllText(Path.Join(folder, index.ToString(System.Globalization.CultureInfo.InvariantCulture)), string.Empty);
            }

            fixture.Open();
            fixture.Host.Navigate(folder);
            fixture.Wait(Count);
            fixture.ShiftDown = true;
            fixture.Host.FileToolbar(Desktop.InvertButton);
            fixture.ShiftDown = false;
            var matched = SendMessage(fixture.List, SelectedFileCount, 0, 0) == Count;
            _ = SendMessage(fixture.Host.Panel, CommandMessage, FilesChanged, 0);
            fixture.Host.FileToolbar(Desktop.ViewButton);
            fixture.Choose(1);
            fixture.Wait(Count);
            var sorted = SendMessage(fixture.List, SelectedFileCount, 0, 0) == Count;
            _ = Directory.CreateDirectory(Path.Join(folder, "Inserted"));
            fixture.Wait(Count + 1);
            var count = SendMessage(fixture.List, SelectedFileCount, 0, 0);
            return [(matched && sorted && count == Count).ToString(), (SendMessage(fixture.List, 0x187, 0, 0) == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Waits for a confirmed rename before following it across both projections.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ConfirmRenameBeforeRefresh()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Count = 3;
            const int Last = 2;
            const uint IsSelected = 0x187;
            using var fixture = new FilesFixture();
            File.WriteAllText(Path.Join(fixture.Data, "Beta.txt"), string.Empty);
            fixture.Open();
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(Count);
            var compactRevision = fixture.Revision;
            fixture.Model.State.Select(1);
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, Count);
            var revision = fixture.Revision;
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            SelectBrowserRow(browser, 1);
            var snapshot = FolderSnapshot.Read(fixture.Data, FolderOrder.Name, CancellationToken.None);
            var early = new FolderView(snapshot, "unmatched", CancellationToken.None);
            const string Name = "Zulu.txt";
            RenameBrowser(browser, FilePart.Rename, Name);
            browser.Publish(revision, early);
            fixture.Host.PublishFiles(compactRevision, early, CancellationToken.None);
            var held = fixture.Count == Count && SendMessage(list, FileCountMessage, 0, 0) == Count;
            fixture.Complete();

            // A pre-rename scan can already be in the UI queue behind the completion callback.
            browser.Publish(revision, early);
            fixture.Host.PublishFiles(compactRevision, early, CancellationToken.None);
            var rejected = fixture.Count == Count && SendMessage(list, FileCountMessage, 0, 0) == Count;
            var followed = SpinWait.SpinUntil(
                () =>
                {
                    fixture.Host.Drain();
                    return fixture.Model.State.SelectedIndex == Last && SendMessage(list, IsSelected, Last, 0) == 1;
                },
                TimeSpan.FromSeconds(BrowserTimeout));
            browser.Activate(FilePart.Properties);
            return [held.ToString(), rejected.ToString(), followed.ToString(), (fixture.PropertyRequests[0].Path == Path.Join(fixture.Data, Name)).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks containment, stale native reads and shifted filtered rows.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReconcileFolderRows()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var path = Path.Combine(root.Path, "Report.txt");
        await File.WriteAllTextAsync(path, string.Empty, token);
        var snapshot = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var previous = new FolderView(snapshot, "Report", token);
        var empty = new FolderView(snapshot, "nothing", token);
        var keys = new HashSet<(string, bool)>();
        int[] rows = [0];
        await Assert.That(previous.Remap(previous, rows, 0, keys)).IsEqualTo(0);
        await Assert.That(previous.Remap(previous, [-1], 1, keys)).IsEqualTo(0);
        await Assert.That(previous.Remap(previous, [previous.Count], 1, keys)).IsEqualTo(0);
        await Assert.That(previous.Remap(previous, rows, 1, keys)).IsEqualTo(1);
        await Assert.That(empty.Remap(previous, rows, 1, keys)).IsEqualTo(0);
        await Assert.That(empty.Remap(previous, [], 0, keys)).IsEqualTo(0);
        await Assert.That(previous.IsRefreshOf(empty, false)).IsFalse();
        await Assert.That(previous.IsRefreshOf(new("places", new Tile("Home", "browse", root.Path)), false)).IsFalse();
        await Assert.That(new FolderView("places").IsRefreshOf(previous, false)).IsFalse();
        File.Move(path, Path.Combine(root.Path, "Other.txt"));
        _ = Directory.CreateDirectory(path);
        var replacement = new FolderView(FolderSnapshot.Read(root.Path, FolderOrder.Name, token), "Report", token);
        await Assert.That(replacement.Remap(previous, rows, 1, keys)).IsEqualTo(0);
    }

    /// <summary>Drives both watchers with changes to a test-owned folder.</summary>
    /// <returns>Selection and action observations.</returns>
    private static List<string> ObserveWatcherSelection()
    {
        const int Three = 3;
        const int Last = 2;
        const uint IsSelected = 0x187;
        using var fixture = new FilesFixture();
        fixture.Open();
        fixture.Host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        SelectBrowserRow(browser, 1);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, -1);
        _ = SendMessage(fixture.Host.Panel, CommandMessage, FilesChanged, 0);
        _ = Directory.CreateDirectory(Path.Join(fixture.Data, "B folder"));
        fixture.Wait(Three);
        WaitBrowser(fixture, browser, Three);
        browser.Activate(FilePart.Properties);
        var trace = new List<string>
        {
            (fixture.PropertyRequests[0].Path == fixture.File).ToString(),
            (SendMessage(fixture.List, SelectedFileCount, 0, 0) == InitialFileCount).ToString(),
            (SendMessage(fixture.List, IsSelected, Last, 0) == 1 && SendMessage(fixture.List, IsSelected, 1, 0) == 0).ToString(),
        };
        File.Move(fixture.File, Path.Join(fixture.Child, "Moved.txt"));
        fixture.Wait(InitialFileCount);
        WaitBrowser(fixture, browser, InitialFileCount);
        browser.Activate(FilePart.Properties);
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == 0 && fixture.PropertyRequests.Count == 1).ToString());
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == 1).ToString());
        trace.Add((fixture.Model.State.SelectedIndex == 0).ToString());
        return trace;
    }
}
