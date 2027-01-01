// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks Explorer view shortcuts on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks view selection, repeat handling and shortcut isolation.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerViewShortcuts()
    {
        var trace = await SessionTrace(CheckExplorerViewShortcuts);
        await Assert.That(trace).IsEqualTo("True:34:38|True:38:38|True:74:38|True:62:38|True:62:38|False:62:38|False:62:38|False:62:38|False:62:38|True|True|62:38");
    }

    /// <summary>Routes modified digits to two independent Explorer windows.</summary>
    /// <returns>View, pass-through and tab selection observations.</returns>
    private static unsafe List<string> CheckExplorerViewShortcuts()
    {
        const int DefaultDpi = 96;
        const int Width = 1400;
        const int Height = 800;
        const int Repeat = 1 << 30;
        const uint KeyDown = 0x100;
        const uint SystemKeyDown = 0x104;
        const uint GetHeight = 0x1A1;
        const uint DpiChanged = 0x2E0;
        using var fixture = new FilesFixture { ControlDown = true, ShiftDown = true };
        var host = fixture.Host;
        using var first = host.OpenExplorer(fixture.Data, [fixture.Child]);
        using var second = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = first.Handle(DpiChanged, DefaultDpi, (nint)(&bounds));
        _ = second.Handle(DpiChanged, DefaultDpi, (nint)(&bounds));
        var list = GetDlgItem(first.Window, Desktop.FolderList);
        var otherList = GetDlgItem(second.Window, Desktop.FolderList);
        bool Press(int key, int data = 0, uint message = KeyDown) =>
            host.RouteKey(new() { Window = list, Message = message, Word = (nuint)key, Data = data }, out _);
        nint RowHeight(nint target) => SendMessage(target, GetHeight, 0, 0);

        string View(bool consumed) => $"{consumed}:{RowHeight(list)}:{RowHeight(otherList)}";

        List<string> trace = [View(Press('5')), View(Press('6')), View(Press('7')), View(Press('8')), View(Press('5', Repeat)), View(Press('4')), View(Press('9'))];
        fixture.WindowsDown = true;
        trace.Add(View(Press('5')));
        fixture.WindowsDown = false;
        trace.Add(View(Press('5', message: SystemKeyDown)));
        fixture.ShiftDown = false;
        trace.Add((Press('2') && first.Directory == fixture.Child).ToString());
        trace.Add((Press('1') && first.Directory == fixture.Data).ToString());
        trace.Add($"{RowHeight(list)}:{RowHeight(otherList)}");
        return trace;
    }
}
