// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises shared type icons and independent thumbnail preferences.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Shares association keys without conflating previews or application resources.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task FileAssociationKeysAreShared()
    {
        const int Small = 47;
        const int Large = 48;
        const int Iterations = 4096;
        var first = new Tile("A", "file", @"C:\A.PNG");
        var second = new Tile("B", "file", @"D:\B.png");
        var app = new Tile("App", "file", @"D:\App.exe");
        var folder = new Tile("Album", "browse", @"D:\Album.png");
        var key = Desktop.FileIconKey(first, Small, true);
        await Assert.That(key).IsEqualTo(".png");
        await Assert.That(Desktop.FileIconKey(second, Large, false)).IsSameReferenceAs(key);
        await Assert.That(Desktop.FileIconKey(first, Large, true)).IsEqualTo(first.Target);
        await Assert.That(Desktop.FileIconKey(app, Small, false)).IsEqualTo(app.Target);
        await Assert.That(Desktop.FileIconKey(folder, Small, false)).IsEqualTo(folder.Target);
        await Assert.That(Desktop.FileIconKey(first with { Remote = true }, Small, false)).IsSameReferenceAs(key);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var shared = true;
        for (var i = 0; i < Iterations; i++)
        {
            shared &= ReferenceEquals(Desktop.FileIconKey(first, Small, true), Desktop.FileIconKey(second, Large, false));
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(shared).IsTrue();
        await Assert.That(bytes).IsEqualTo(0L);
    }

    /// <summary>Retains per-path resources, registered system consoles and unknown types.</summary>
    /// <returns>Assertions on the key policy.</returns>
    [Test]
    public async Task OrdinaryAssociationBoundaries()
    {
        const int Preview = 96;
        foreach (var extension in new[] { ".exe", ".dll", ".ico", ".lnk", ".msc", ".unknown", ".jpg", ".docx" })
        {
            var file = new Tile("File", "file", @"C:\sample" + extension);
            await Assert.That(Desktop.FileIconKey(file, Preview, true)).IsSameReferenceAs(file.Target);
        }

        var code = new Tile("Code", "file", @"C:\Source\Program.CS");
        await Assert.That(Desktop.FileIconKey(code, Preview, true)).IsEqualTo(".cs");
        await Assert.That(Desktop.FileIconKey(code with { Remote = true }, Preview, true)).IsEqualTo(".cs");
    }

    /// <summary>Only approved suffixes can reach the icon worker for unavailable or redirected items.</summary>
    /// <returns>Assertions on shared association keys and rejected original paths.</returns>
    [Test]
    public async Task CloudArtworkUsesOnlyRegisteredTypes()
    {
        const int Preview = 96;
        const int TooLarge = 257;
        var album = new Tile("Album", "file", @"C:\Music\Track.FLAC");
        var key = Desktop.FileIconKey(album, Preview, false);
        await Assert.That(key).IsEqualTo(".flac");
        await Assert.That(Desktop.FileIconKey(album, Preview, true)).IsSameReferenceAs(album.Target);
        await Assert.That(Desktop.FileIconKey(album, TooLarge, true)).IsSameReferenceAs(key);
        foreach (var row in new[]
        {
            album with { Remote = true },
            album with { Redirected = true },
            album with { Target = @"\\host\share\track.flac" },
            album with { Target = "//host/share/track.flac" },
        })
        {
            await Assert.That(Desktop.FileIconKey(row, Preview, true)).IsSameReferenceAs(key);
            await Assert.That(Desktop.FileIconKey(row with { Target = $"{row.Target}.exe" }, Preview, true)).IsNull();
        }

        await Assert.That(Desktop.IconPath(album with { Redirected = true })).IsNull();
    }

    /// <summary>Changing the list preference must leave other windows and folder generations intact.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ThumbnailMenusAreIndependent()
    {
        var trace = await SessionTrace(CheckThumbnailMenus);
        await Assert.That(trace).IsEqualTo("True|False|True|False|True|True");
    }

    /// <summary>Exercises native popup tracking and both paint paths.</summary>
    /// <returns>Menu observations and generation stability.</returns>
    private static List<string> CheckThumbnailMenus()
    {
        using var fixture = new FilesFixture();
        fixture.Open();
        fixture.Host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var revision = fixture.Revision;
        List<string> trace = [];
        var command = Desktop.ViewThumbnails;
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add(Checked(menu, Desktop.ViewThumbnails).ToString());
            return command;
        };

        static void Show(nint window, nint target)
        {
            _ = SendMessage(window, Desktop.FileContextMessage, (nuint)target, -1);
            _ = UpdateWindow(target);
            _ = UpdateWindow(window);
        }

        Show(browser.Window, list);
        command = Desktop.ViewTiles;
        Show(browser.Window, list);
        command = Desktop.ViewThumbnails;
        Show(fixture.Host.Panel, fixture.List);
        Show(browser.Window, list);
        command = 0;
        Show(browser.Window, list);
        trace.Add((fixture.Revision == revision).ToString());
        return trace;
    }
}
