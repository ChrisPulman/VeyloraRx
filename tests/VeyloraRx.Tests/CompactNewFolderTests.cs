// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises the compact new-folder shortcut without creating files.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks focus, modifiers, repeated keys and folder availability.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactNewFolderShortcut()
    {
        var trace = await SessionTrace(CheckCompactNewFolder);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Protects an active transfer from another folder command.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactNewFolderDuringTransfer()
    {
        var trace = await SessionTrace(CheckCompactNewFolderDuringTransfer);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Keeps the existing new-window shortcut when Shift is released.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactControlNOpensWindow()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture { ControlDown = true };
            fixture.Open();
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            var handled = CompactKey(fixture, 'N');
            return [handled.ToString(), (!fixture.Model.State.IsOpen).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Holds a private copy until the shortcut has been checked.</summary>
    /// <returns>Transfer and prompt observations.</returns>
    private static List<string> CheckCompactNewFolderDuringTransfer()
    {
        const int Timeout = 5;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var fixture = new FilesFixture(copy: (_, _, _) =>
        {
            started.Set();
            _ = release.Wait(TimeSpan.FromSeconds(Timeout));
        }) { ControlDown = true };
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, 0);
        SelectBrowserRow(first, 1);
        first.Activate(FilePart.Copy);
        second.Activate(FilePart.Paste);
        try
        {
            var trace = new List<string> { started.Wait(TimeSpan.FromSeconds(Timeout)).ToString() };
            fixture.Open();
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            fixture.ShiftDown = true;
            trace.Add(CompactKey(fixture, 'N').ToString());
            trace.Add((fixture.Count == InitialFileCount).ToString());
            release.Set();
            fixture.Complete();
            fixture.Wait(InitialFileCount);
            trace.Add(CompactKey(fixture, 'N').ToString());
            trace.Add((fixture.Host.ResultAt(0).Title == "Create folder").ToString());
            return trace;
        }
        finally
        {
            release.Set();
        }
    }

    /// <summary>Uses private surfaces and keeps the new-folder prompt unsubmitted.</summary>
    /// <returns>Shortcut observations in order.</returns>
    private static List<string> CheckCompactNewFolder()
    {
        const uint Down = 0x100;
        const uint Up = 0x101;
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var key = new NativeMessage { Window = fixture.List, Message = Down, Word = 'N' };
        var trace = new List<string>();
        fixture.ShiftDown = true;
        fixture.WindowsDown = true;
        trace.Add((!host.RouteKey(key, out var pass) && pass).ToString());
        fixture.WindowsDown = false;
        trace.Add((!host.RouteKey(key with { Window = GetDlgItem(host.Panel, BrowserSearch) }, out _)).ToString());
        trace.Add(host.RouteKey(key with { Data = Repeat }, out _).ToString());
        trace.Add((fixture.Count == InitialFileCount).ToString());
        host.Navigate(string.Empty);
        trace.Add(host.RouteKey(key, out _).ToString());
        fixture.Wait(1);
        trace.Add(host.RouteKey(key, out _).ToString());
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        trace.Add(host.RouteKey(key, out _).ToString());
        trace.Add((host.ResultAt(0).Title == "Create folder").ToString());
        trace.Add(host.RouteKey(key with { Message = Up }, out _).ToString());
        return trace;
    }
}
