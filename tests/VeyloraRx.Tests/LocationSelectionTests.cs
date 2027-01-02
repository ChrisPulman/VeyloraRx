// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises the shared location feed with isolated drive and account rows.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Distinguishes a cloud location from the drive at the same path in both views.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ConnectedLocationSelection()
    {
        var trace = await SessionTrace(static () =>
        {
            const uint Selected = 0x187;
            const int Removed = 0x8004;
            Tile[] roots = [];
            using var fixture = new FilesFixture(cloud: () => Volatile.Read(ref roots));
            fixture.Open();
            var host = fixture.Host;
            using var browser = host.OpenExplorer(string.Empty);
            WaitBrowser(fixture, browser, 1);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            SelectBrowserRow(browser, 0);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);

            Volatile.Write(ref roots, [new("Account", BrowseLocation, fixture.Data)]);
            host.RefreshLocations();
            WaitBrowser(fixture, browser, InitialFileCount);
            fixture.Wait(InitialFileCount);
            var drive = SendMessage(list, Selected, 1, 0) == 1 && SendMessage(fixture.List, Selected, 1, 0) == 1;

            SelectBrowserRow(browser, 0);
            Volatile.Write(ref roots, []);
            host.RefreshLocations();
            WaitBrowser(fixture, browser, 1);
            fixture.Wait(1);
            var removed = SendMessage(list, SelectedFileCount, 0, 0) == 0 && SendMessage(fixture.List, Selected, 0, 0) == 1;

            SelectBrowserRow(browser, 0);
            Volatile.Write(ref roots, [new("Account", BrowseLocation, fixture.Child)]);
            host.DeviceChanged(Removed);
            WaitBrowser(fixture, browser, InitialFileCount);
            fixture.Wait(InitialFileCount);
            var cleared = SendMessage(list, SelectedFileCount, 0, 0) == 0 && SendMessage(fixture.List, SelectedFileCount, 0, 0) == 0;
            return [drive.ToString(), removed.ToString(), cleared.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Tracks locations by kind and path independently of captions and ordering.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ReconcileLocations()
    {
        const string Label = "Account";
        const int Drives = 2;
        var left = new Tile(Label, BrowseLocation, @"C:\one");
        var right = new Tile(Label, BrowseLocation, @"C:\two");
        var previous = new FolderView(Label, left, right) { FirstDrive = Drives };
        var reordered = new FolderView(Label, right, left) { FirstDrive = Drives };
        var replacement = new FolderView(Label, right) { FirstDrive = 1 };
        var menu = new FolderView(Label, left);
        await Assert.That(reordered.IsRefreshOf(menu, false)).IsFalse();
        await Assert.That(reordered.IsRefreshOf(previous, false)).IsTrue();
        await Assert.That(reordered.ScrollAnchor(previous, 1, [])).IsEqualTo(0);
        await Assert.That(replacement.Remap(previous, [0], 1, [])).IsEqualTo(0);
        int[] batch = [0, 1];
        await Assert.That(replacement.Remap(previous, batch, batch.Length, [])).IsEqualTo(1);
        await Assert.That(batch[0]).IsEqualTo(0);
    }
}
