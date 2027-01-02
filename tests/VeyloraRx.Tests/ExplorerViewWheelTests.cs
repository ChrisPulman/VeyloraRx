// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks per-window view cycling on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks reverse cycling, precision deltas and native input isolation.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ExplorerViewWheel()
    {
        var trace = await SessionTrace(CheckExplorerViewWheel);
        await Assert.That(trace).IsEqualTo("True:30|True:38|True:38|True:30|True:56|True:38|False:38|False:38|False:38|False:38|True|True");
    }

    /// <summary>Routes wheel messages to two independent file lists.</summary>
    /// <returns>Consumed flags, row heights and preserved selection.</returns>
    private static unsafe List<string> CheckExplorerViewWheel()
    {
        const int Width = 1400;
        const int Height = 800;
        const int Dpi = 96;
        const int Notch = 120;
        const int Half = Notch / 2;
        const int DefaultHeight = 38;
        const int Control = 8;
        const int ControlShift = 12;
        const int Forward = 4 * Notch;
        const int Reverse = -5 * Notch;
        using var fixture = new FilesFixture();
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = first.Handle(0x2E0, Dpi, (nint)(&bounds));
        _ = second.Handle(0x2E0, Dpi, (nint)(&bounds));
        var list = GetDlgItem(first.Window, Desktop.FolderList);
        var other = GetDlgItem(second.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        string Wheel(int delta, int modifiers = Control, nint target = 0)
        {
            var consumed = fixture.Host.RouteKey(new() { Window = target == 0 ? list : target, Message = 0x20A, Word = ((nuint)(ushort)(short)delta << 16) | (uint)modifiers }, out _);
            list = GetDlgItem(first.Window, Desktop.FolderList);
            return $"{consumed}:{SendMessage(list, 0x1A1, 0, 0)}";
        }

        List<string> trace = [Wheel(Notch), Wheel(-Notch), Wheel(Half), Wheel(Half), Wheel(Forward), Wheel(Reverse),
                Wheel(Notch, ControlShift), Wheel(Notch, 0), Wheel(Notch, target: first.Window)];
        fixture.WindowsDown = true;
        trace.Add(Wheel(Notch));
        trace.Add((SendMessage(other, 0x1A1, 0, 0) == DefaultHeight).ToString());
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == 1).ToString());
        return trace;
    }
}
