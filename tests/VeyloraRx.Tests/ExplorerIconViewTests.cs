// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks icon view menu, keyboard and toolbar mappings.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks focus, blank space, second-column gestures and restoring a multi-selection.</summary>
    /// <returns>Native interaction assertions.</returns>
    [Test]
    public async Task ExplorerGridSelection()
    {
        var trace = await SessionTrace(GridSelection);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Maps each Windows-style icon shortcut to the matching native menu command.</summary>
    /// <param name="key">Shortcut digit.</param>
    /// <param name="command">Native menu command.</param>
    /// <param name="size">Unscaled icon size.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments('1', Desktop.ViewExtraLargeIcons, 160)]
    [Arguments('2', Desktop.ViewLargeIcons, 96)]
    [Arguments('3', Desktop.ViewMediumIcons, 48)]
    [Arguments('4', Desktop.ViewSmallIcons, 16)]
    public async Task ExplorerIconViewMapping(char key, int command, int size)
    {
        var rows = ExplorerRows.FromKey(key);
        await Assert.That(rows).IsNotNull();
        await Assert.That(rows!.Command).IsEqualTo(command);
        await Assert.That(rows.IconSize).IsEqualTo(size);
        await Assert.That(rows.Wide).IsTrue();
        await Assert.That(rows.Menu).EndsWith($"Ctrl+Shift+{key}");
        await Assert.That(ExplorerRows.FromCommand(command)).IsEqualTo(rows);
    }

    /// <summary>Preserves existing layouts while traversing every icon size in both directions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExplorerIconViewCycle()
    {
        ExplorerRows[] layouts =
        [
            ExplorerRows.Details,
            ExplorerRows.Compact,
            ExplorerRows.Content,
            ExplorerRows.List,
            ExplorerRows.Tiles,
            ExplorerRows.SmallIcons,
            ExplorerRows.MediumIcons,
            ExplorerRows.LargeIcons,
            ExplorerRows.ExtraLargeIcons,
        ];
        for (var index = 0; index < layouts.Length; index++)
        {
            var current = layouts[index];
            var next = layouts[(index + 1) % layouts.Length];
            await Assert.That(current.Next).IsEqualTo(next);
            await Assert.That(next.Previous).IsEqualTo(current);
            await Assert.That(ExplorerRows.FromCommand(current.Command)).IsEqualTo(current);
        }

        await Assert.That(ExplorerRows.Details.IconSize).IsEqualTo(0);
        await Assert.That(ExplorerRows.FromKey('9')).IsNull();
    }

    /// <summary>Uses a real virtual list on the private test desktop.</summary>
    /// <returns>Grid observations in gesture order.</returns>
    private static unsafe List<string> GridSelection()
    {
        const int Width = 1600;
        const int Height = 760;
        const int Dpi = 96;
        const int Extra = 8;
        const uint GetSelected = 0x187;
        const uint Down = 0x201;
        using var fixture = new FilesFixture { ControlDown = true, ShiftDown = true };
        for (var i = 0; i < Extra; i++)
        {
            File.WriteAllText(Path.Combine(fixture.Data, $"Grid{i}.txt"), string.Empty);
        }

        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount + Extra);
        var frame = browser.Window;
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = browser.Handle(0x2E0, Dpi, (nint)(&bounds));
        var list = GetDlgItem(frame, Desktop.FolderList);
        _ = SetFocus(list);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        bool Press(char key) => browser.Key(new() { Window = list, Message = 0x100, Word = key });
        var trace = new List<string> { Press('1').ToString() };
        list = GetDlgItem(frame, Desktop.FolderList);
        trace.Add((GetFocus() == list).ToString());
        var target = 1;
        while (target < Extra && Desktop.ExplorerWindow.CellBounds(list, target).Left == 0)
        {
            target++;
        }

        var cell = Desktop.ExplorerWindow.CellBounds(list, target);
        trace.Add((cell.Left == browser.ColumnWidth && cell.Left > 0).ToString());
        browser.Activate(FilePart.Checks);
        var click = new NativeMessage { Window = list, Message = Down, Word = 1, Data = cell.Left + 1 };
        trace.Add(browser.Key(click).ToString());
        trace.Add((SendMessage(list, GetSelected, (nuint)target, 0) == 1).ToString());
        trace.Add(browser.Key(click with { Data = 1 }).ToString());
        GridPointer(browser, list, click, cell, trace);
        trace.Add(Press('6').ToString());
        list = GetDlgItem(frame, Desktop.FolderList);
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == InitialFileCount && SendMessage(list, GetSelected, (nuint)target, 0) == 1).ToString());
        return trace;
    }

    /// <summary>Checks the icon gutter and rejects points outside the cell.</summary>
    /// <param name="browser">Live file window.</param>
    /// <param name="list">Current grid.</param>
    /// <param name="click">Checkbox input.</param>
    /// <param name="cell">Second column.</param>
    /// <param name="trace">Recorded observations.</param>
    private static void GridPointer(Desktop.ExplorerWindow browser, nint list, in NativeMessage click, NativeRect cell, List<string> trace)
    {
        const int Bits = 16;
        const int Outside = -1;
        var middle = (cell.Left + cell.Right) >> 1;
        trace.Add((!browser.Key(click with { Data = cell.Right - 1 })).ToString());
        trace.Add(browser.Key(click with { Data = middle | (1 << Bits) }).ToString());
        _ = SendMessage(browser.Window, 0x1F, 0, 0);
        _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, MenuPoint(list, 0));
        var outside = ((long)Outside << (Bits + Bits)) | (uint)middle;
        var invalid = Desktop.ExplorerWindow.GridIndex(list, outside, 0) == -1;
        invalid &= Desktop.ExplorerWindow.GridIndex(list, uint.MaxValue, 0) == -1;
        invalid &= !browser.Key(click with { Data = middle | (Outside << Bits) });
        trace.Add(invalid.ToString());
    }
}
