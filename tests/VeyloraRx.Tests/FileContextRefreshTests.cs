// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Revalidates selected identities when a watcher publishes inside a native popup.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Keeps commands on surviving files and rejects commands on removed files.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FileContextSurvivesFolderRefresh()
    {
        var trace = await SessionTrace(TraceRefreshedFileContext);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Runs real projection replacement while the popup tracker owns input.</summary>
    /// <returns>Observed shell targets.</returns>
    private static List<string> TraceRefreshedFileContext()
    {
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        SelectBrowserRow(browser, 1);
        fixture.Popup = (_, _, _, _) =>
        {
            browser.Activate(FilePart.Refresh);
            WaitBrowser(fixture, browser, InitialFileCount);
            return (int)FilePart.Properties;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        var trace = new List<string> { (fixture.PropertyRequests.Count == 1 && fixture.PropertyRequests[0].Path == fixture.File).ToString() };

        // A newly inserted earlier file shifts the selected native index.
        var earlier = Path.Join(fixture.Data, "Aardvark.txt");
        fixture.Popup = (_, _, _, _) =>
        {
            File.WriteAllText(earlier, "earlier");
            browser.Activate(FilePart.Refresh);
            WaitBrowser(fixture, browser, InitialFileCount + 1);
            return (int)FilePart.CopyPath;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((fixture.PathWrites.Count == 1 && fixture.PathWrites[0].Text.Contains(fixture.File, StringComparison.Ordinal)).ToString());

        fixture.Popup = (_, _, _, _) =>
        {
            File.Delete(fixture.File);
            browser.Activate(FilePart.Refresh);
            WaitBrowser(fixture, browser, InitialFileCount);
            return (int)FilePart.Properties;
        };
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((fixture.PropertyRequests.Count == 1).ToString());
        return trace;
    }
}
