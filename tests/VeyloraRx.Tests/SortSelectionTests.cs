// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks the identity of marked rows when changing folder order.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Reverses independent groups without building a name table.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReverseFolderGroups()
    {
        using var fixture = new SessionRoot();
        var token = CancellationToken.None;
        foreach (var name in new[] { "A", "B" })
        {
            _ = Directory.CreateDirectory(Path.Join(fixture.Path, name));
            await File.WriteAllTextAsync(Path.Join(fixture.Path, $"{name}.txt"), string.Empty, token);
        }

        await File.WriteAllTextAsync(Path.Join(fixture.Path, "C.txt"), string.Empty, token);
        var snapshot = FolderSnapshot.Read(fixture.Path, FolderOrder.Name, token);
        var forward = new FolderView(snapshot, string.Empty, token);
        var backward = new FolderView(snapshot.Reorder(FolderOrder.Name, true, token), string.Empty, token);
        var keys = new HashSet<(string, bool)>();
        int[] rows = [0, 2, 3];
        await Assert.That(backward.Remap(forward, rows, rows.Length, keys)).IsEqualTo(rows.Length);
        await Assert.That(string.Join(",", rows)).IsEqualTo("1,3,4");
        var filtered = new FolderView(snapshot, "B.txt", token);
        int[] single = [0];
        await Assert.That(backward.Remap(filtered, single, 1, keys)).IsEqualTo(1);
        await Assert.That(backward.Row(single[0]).Title).IsEqualTo("B.txt");
    }

    /// <summary>Follows a rename from another window while the compact list shows menu commands.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RenameWhileViewingMenu()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Total = 3;
            const int Last = 2;
            const string NewName = "Zulu.txt";
            using var fixture = new FilesFixture();
            File.WriteAllText(Path.Join(fixture.Data, "Beta.txt"), string.Empty);
            var host = fixture.Host;
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(Total);
            fixture.Model.State.Select(1);
            host.FileToolbar(Desktop.ViewButton);
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, Total);
            SelectBrowserRow(browser, 1);
            RenameBrowser(browser, FilePart.Rename, NewName);
            fixture.Complete();
            host.FileCommand("refresh");
            fixture.Wait(Total);
            return [host.ResultAt(fixture.Model.State.SelectedIndex).Title, (SendMessage(fixture.List, 0x187, Last, 0) == 1).ToString()];
        });
        await Assert.That(trace).IsEqualTo("Zulu.txt|True");
    }

    /// <summary>Checks the actual property target and the compact filter after reordering.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SortSelectedFile()
    {
        var trace = await SessionTrace(static () =>
        {
            const int EditControl = 200;
            const int Total = 3;
            using var fixture = new FilesFixture();
            File.WriteAllText(Path.Join(fixture.Data, "Zulu.txt"), string.Empty);
            var host = fixture.Host;
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, Total);
            SelectBrowserRow(browser, 1);
            browser.Activate(FilePart.Name);
            WaitBrowser(fixture, browser, Total);
            browser.Activate(FilePart.Properties);
            var correct = fixture.PropertyRequests[^1] == (browser.Window, fixture.File);
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(Total);
            _ = SetWindowText(GetDlgItem(host.Panel, EditControl), ".txt");
            fixture.Wait(InitialFileCount);
            host.FileToolbar(Desktop.ViewButton);
            fixture.Choose(1);
            fixture.Wait(InitialFileCount);
            var marked = SendMessage(fixture.List, 0x187, 1, 0) == 1 && host.ResultAt(1).Target == fixture.File;
            var query = fixture.Model.State.Query;
            _ = SetWindowText(GetDlgItem(host.Panel, EditControl), "unmatched");
            fixture.Wait(0);
            host.FileToolbar(Desktop.ViewButton);
            File.WriteAllText(Path.Join(fixture.Data, "unmatched.txt"), string.Empty);
            host.FileCommand("refresh");
            fixture.Wait(1);
            return [correct.ToString(), marked.ToString(), query];
        });
        await Assert.That(trace).IsEqualTo("True|True|.txt");
    }
}
