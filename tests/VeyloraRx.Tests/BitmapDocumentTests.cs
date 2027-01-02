// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks image creation from the actual compact and standalone menus.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Uses both file views and checks a conflicting name leaves the original untouched.</summary>
    /// <returns>Private desktop observations.</returns>
    [Test]
    public async Task BitmapMenuCreation()
    {
        var trace = await SessionTrace(CreateBitmapDocuments);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Creates two images in an isolated folder and retries the first name.</summary>
    /// <returns>Observed files and failure state.</returns>
    private static List<string> CreateBitmapDocuments()
    {
        const string Original = "User content";
        using var fixture = new FilesFixture();
        fixture.Open();
        fixture.Host.Navigate(fixture.Child);
        fixture.Wait(0);
        fixture.Host.FileToolbar(Desktop.FilesButton);
        var options = fixture.Count;
        fixture.Host.FileToolbar(Desktop.FilesButton);
        var stable = options == fixture.Count;
        fixture.ChooseAction("new-bitmap");
        fixture.Model.State.SetQuery("Canvas");
        fixture.Choose(0);
        fixture.Complete();
        var first = Path.Join(fixture.Child, "Canvas.bmp");
        var trace = new List<string> { stable.ToString(), File.Exists(first).ToString() };
        File.WriteAllText(first, Original);
        using var browser = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, browser, 1);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        fixture.Popup = static (_, _, _, _) => (int)FilePart.NewBitmap;
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        var box = GetDlgItem(browser.Window, LocationBox);
        _ = SetWindowText(box, "Draft.BMP");
        _ = browser.Key(new() { Window = box, Message = 0x100, Word = SubmitKey });
        fixture.Complete();
        var second = Path.Join(fixture.Child, "Draft.BMP");
        trace.Add(File.Exists(second).ToString());
        WaitBrowser(fixture, browser, InitialFileCount);
        RenameBrowser(browser, FilePart.NewBitmap, "Canvas.bmp");
        fixture.Complete();
        trace.Add((File.ReadAllText(first) == Original).ToString());
        trace.Add((fixture.Model.Alerts.Count == 1 && Directory.GetFiles(fixture.Child).Length == InitialFileCount).ToString());
        return trace;
    }
}
