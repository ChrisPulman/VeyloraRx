// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Provides mouse, touchpad and keyboard navigation for result lists.</summary>
internal sealed partial class Desktop
{
    /// <summary>Moves one viewport up without executing the current row.</summary>
    internal const int PreviousPageButton = 108;

    /// <summary>Moves one viewport down without executing the current row.</summary>
    internal const int NextPageButton = 109;

    /// <summary>Standard vertical wheel input.</summary>
    private const uint MouseWheel = 0x20A;

    /// <summary>Page up virtual key.</summary>
    private const int PageUpKey = 0x21;

    /// <summary>Page down virtual key.</summary>
    private const int PageDownKey = 0x22;

    /// <summary>Retains sub-notch motion from precision wheels.</summary>
    private int _wheelRemainder;

    /// <summary>Gets the live system setting for wheel input.</summary>
    internal Func<uint> ScrollLines { get; init; } = ReadScrollLines;

    /// <summary>Reads lines per notch including zero and page mode.</summary>
    /// <returns>The system preference, initially zero if unavailable.</returns>
    internal static uint ReadScrollLines()
    {
        const uint GetWheelScrollLines = 0x68;
        _ = ReadWheelSetting(GetWheelScrollLines, 0, out var lines, 0);
        return lines;
    }

    /// <summary>Only show navigation controls when the results do not fit.</summary>
    private void ArrangePaging()
    {
        ArrangePinActions();
        ArrangeFileButtons();
        var overflow = !_gallery && ResultCount > _grid.PageRows;
        MoveControl(GetDlgItem(Panel, PreviousPageButton), overflow ? _grid.PreviousPage : default);
        MoveControl(GetDlgItem(Panel, NextPageButton), overflow ? _grid.NextPage : default);
    }

    /// <summary>Scrolls just the panel list and leaves modified gestures with Windows.</summary>
    /// <param name="message">Wheel input before dialog translation.</param>
    /// <returns>Whether VeyloraRx owns this gesture.</returns>
    private bool ScrollResults(in NativeMessage message)
    {
        const int WheelDelta = 120;
        const int HighWord = 16;
        const int Modifiers = 0xC;
        if (!State.IsOpen || _gallery || (message.Word & Modifiers) != 0 || (message.Window != Panel && IsChild(Panel, message.Window) == 0))
        {
            return false;
        }

        _wheelRemainder += (short)(message.Word >> HighWord);
        var notches = _wheelRemainder / WheelDelta;
        _wheelRemainder %= WheelDelta;
        if (notches != 0 && ResultCount > _grid.PageRows)
        {
            var lines = (int)Math.Min(ScrollLines(), (uint)_grid.PageRows);
            ScrollBy(-notches * lines, State.SelectedIndex);
        }

        return true;
    }

    /// <summary>Pages by the visible row count and clamps at the list ends.</summary>
    /// <param name="previous">Whether to move toward the start.</param>
    private void ChangePage(bool previous)
    {
        var step = previous ? -_grid.PageRows : _grid.PageRows;
        var selected = Math.Clamp(State.SelectedIndex + step, 0, Math.Max(0, ResultCount - 1));
        ScrollBy(step, selected);
    }

    /// <summary>Moves the native viewport while keeping a visible selection.</summary>
    /// <param name="lines">Signed distance in rows.</param>
    /// <param name="selected">Desired selection after scrolling.</param>
    private void ScrollBy(int lines, int selected)
    {
        const int GetTopIndex = 0x18E;
        const int SetTopIndex = 0x197;
        var first = (int)SendMessage(ListWindow, GetTopIndex, 0, 0);
        var top = Math.Clamp(first + lines, 0, Math.Max(0, ResultCount - _grid.PageRows));
        if (top != first)
        {
            _ = SendMessage(ListWindow, SetTopIndex, (nuint)top, 0);
        }

        if (_compactCount == 1)
        {
            State.Select(Math.Clamp(selected, top, top + _grid.PageRows - 1));
        }
    }
}
