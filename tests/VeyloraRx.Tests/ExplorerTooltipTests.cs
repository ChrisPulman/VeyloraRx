// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks native hover registration and fresh accessible captions on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Verifies subclass tracking, callback captions, notification filtering and deterministic disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExplorerNativeTooltips()
    {
        var trace = await SessionTrace(TraceNativeTooltips);
        await Assert.That(trace).IsEqualTo("True|True|Back|View (Tiles)|True|True|True|True|True");
    }

    /// <summary>Uses the real tooltip common control without interactive pointer input.</summary>
    /// <returns>Registration and caption observations.</returns>
    private static unsafe List<string> TraceNativeTooltips()
    {
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var tips = browser.Tooltips;
        var control = GetDlgItem(browser.Window, (int)FilePart.Back);
        char* caption = stackalloc char[ExplorerTooltips.Description.Capacity];
        var tool = new ExplorerTooltips.Tool { Size = (uint)sizeof(ExplorerTooltips.Tool), Flags = 1, Parent = browser.Window, Id = (nuint)control, Text = (nint)caption };
        var trace = new List<string> { (SendMessage(tips.Window, 0x0435, 0, (nint)(&tool)) != 0).ToString() };
        trace.Add(((tool.Flags & 0x11) == 0x11).ToString());
        const int NotificationBytes = 256;
        const uint GetDescription = unchecked((uint)-530);
        byte* storage = stackalloc byte[NotificationBytes];
        ref var request = ref *(ExplorerTooltips.Description*)storage;
        request = new ExplorerTooltips.Description { Window = tips.Window, Id = (nuint)control, Code = GetDescription };
        _ = tips.Describe((nint)storage);
        trace.Add(new((char*)request.Text));
        _ = SetWindowText(control, "View (Tiles)");
        _ = tips.Describe((nint)storage);
        trace.Add(new((char*)request.Text));
        request.Code = 0;
        _ = browser.Handle(0x004E, 0, (nint)storage);
        trace.Add((!tips.Describe((nint)storage)).ToString());
        request.Window = browser.Window;
        request.Code = GetDescription;
        trace.Add((!tips.Describe((nint)storage)).ToString());
        request.Window = browser.Tooltips.Window;
        trace.Add((browser.Handle(0x004E, 0, (nint)storage) == 0 && new string((char*)request.Text) == "View (Tiles)").ToString());
        trace.Add((GetClientRect(tips.Window, out _) != 0).ToString());
        trace.Add((!tips.Describe(0)).ToString());
        return trace;
    }
}
