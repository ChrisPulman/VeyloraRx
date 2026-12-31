// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Tests the native application chooser contract on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks picker ownership, cancellation, failures and single-file routing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OpenWithActions()
    {
        var trace = await SessionTrace(CheckOpenWith);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Captures the actual pinned request without displaying a system dialog.</summary>
    /// <returns>Observations from both file surfaces.</returns>
    private static List<string> CheckOpenWith()
    {
        const int Execute = 4;
        const int PickerOffset = 5;
        const int ExpectedRequests = 5;
        const int Cancelled = unchecked((int)0x800704C7);
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var requests = fixture.OpenWithRequests;
        var trace = new List<string>();
        browser.Activate(FilePart.OpenWith);
        var error = host.ShowOpenWith(browser.Window, new("Bad", "file", "relative"));
        trace.Add((requests.Count == 0 && !string.IsNullOrEmpty(error)).ToString());
        SelectBrowserRow(browser, 1);
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.OpenWith, 0);
        trace.Add((requests.Count == 1 && requests[0] == (browser.Window, fixture.File, 0, Execute)).ToString());
        fixture.PickerResult = Cancelled;
        browser.Activate(FilePart.OpenWith);
        trace.Add((requests.Count == InitialFileCount).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(1);
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(fixture.Count - PickerOffset);
        trace.Add((requests[^1] == (host.Panel, fixture.File, 0, Execute)).ToString());
        trace.Add((fixture.Model.State.Page == ShellPage.Files).ToString());
        fixture.PickerResult = -1;
        host.FileCommand("open-with");
        trace.Add((fixture.Model.State.Page == ShellPage.Notifications).ToString());
        fixture.PickerResult = 0;
        fixture.Open(InitialFileCount);
        fixture.Model.State.Select(1);
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(fixture.Count - PickerOffset);
        trace.Add((!fixture.Model.State.IsOpen && requests.Count == ExpectedRequests).ToString());
        trace.Add((fixture.Launches.Count == 0 && fixture.PropertyRequests.Count == 0).ToString());
        return trace;
    }
}
