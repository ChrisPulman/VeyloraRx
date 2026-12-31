// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Exercises no-overwrite text creation in both file surfaces.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Creates only in the fixture and checks the actual file names and contents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreateTextDocuments()
    {
        var trace = await SessionTrace(CheckDocuments);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks an empty folder menu, the standalone toolbar and a duplicate name.</summary>
    /// <returns>Results from the private desktop.</returns>
    private static List<string> CheckDocuments()
    {
        using var fixture = new FilesFixture();
        fixture.Open();
        fixture.Host.Navigate(fixture.Child);
        fixture.Wait(0);
        fixture.Host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(1);
        fixture.Model.State.SetQuery("Meeting notes");
        fixture.Choose(0);
        fixture.Complete();
        var path = Path.Combine(fixture.Child, "Meeting notes.txt");
        var trace = new List<string> { (new FileInfo(path).Length == 0).ToString() };
        File.WriteAllText(path, "Original");
        using var browser = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, browser, 1);
        RenameBrowser(browser, FilePart.NewText, "Minutes.TXT");
        fixture.Complete();
        trace.Add((new FileInfo(Path.Combine(fixture.Child, "Minutes.TXT")).Length == 0).ToString());
        RenameBrowser(browser, FilePart.NewText, "Meeting notes.txt");
        fixture.Complete();
        trace.Add((File.ReadAllText(path) == "Original").ToString());
        RenameBrowser(browser, FilePart.NewText, "../escaped");
        fixture.Complete();
        trace.Add((!File.Exists(Path.Combine(fixture.Data, "escaped.txt"))).ToString());
        return trace;
    }
}
