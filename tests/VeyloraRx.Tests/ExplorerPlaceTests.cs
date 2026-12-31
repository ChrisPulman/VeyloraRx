// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Windows virtual destinations in both file views.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks fixed commands and catalog-only address resolution.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExplorerShellPlaces()
    {
        var trace = await SessionTrace(CheckShellPlaces);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Intercepts native requests without opening user folders.</summary>
    /// <returns>Command observations.</returns>
    private static List<string> CheckShellPlaces()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var requests = fixture.PlaceRequests;
        var trace = new List<string>();
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.Network, 0);
        browser.Activate(FilePart.RecycleBin);
        trace.Add(requests.SequenceEqual([Desktop.NetworkAction, "recycle-bin"]).ToString());
        var matched = true;
        foreach (var pair in WindowsShortcuts.Folders)
        {
            RenameBrowser(browser, FilePart.Address, pair.Value.ToUpperInvariant());
            matched &= requests[^1] == pair.Key;
        }

        trace.Add((matched && requests.Count == WindowsShortcuts.Folders.Count + InitialFileCount).ToString());
        var before = requests.Count;
        RenameBrowser(browser, FilePart.Address, "shell:Libraries /extra");
        RenameBrowser(browser, FilePart.Address, "shell:Unknown");
        trace.Add((requests.Count == before && browser.Directory == fixture.Data).ToString());
        fixture.Open();
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(0);
        trace.Add((requests[^1] == Desktop.NetworkAction && !fixture.Model.State.IsOpen).ToString());
        fixture.Open();
        fixture.FailLaunch = true;
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(1);
        trace.Add((requests[^1] == "recycle-bin" && fixture.Model.State.Page == ShellPage.Notifications).ToString());
        browser.Activate(FilePart.Network);
        trace.Add((requests[^1] == Desktop.NetworkAction && fixture.Launches.Count == 0 && browser.Directory == fixture.Data).ToString());
        return trace;
    }
}
