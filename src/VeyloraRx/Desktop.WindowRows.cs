// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Keeps the switcher stable while applications publish progress in their titles.</summary>
internal sealed partial class Desktop
{
    /// <summary>Dismisses only the switcher, leaving its selected application open.</summary>
    internal const int CloseViewButton = 118;

    /// <summary>Refreshes changed captions in place when the visible window set is stable.</summary>
    internal void RefreshWindowRows()
    {
        if (State.Page != ShellPage.Windows || State.Query.Length != 0 || _model.ApplicationFilter is not null || !SameWindowOrder())
        {
            Refresh();
            return;
        }

        const uint GetTop = 0x18E;
        const uint SetTop = 0x197;
        const uint DeleteString = 0x182;
        const uint InsertString = 0x181;
        var rows = _model.Rows;
        var top = SendMessage(ListWindow, GetTop, 0, 0);
        var changed = false;
        for (var i = 0; i < rows.Count; i++)
        {
            var task = _model.Windows[i];
            var previous = rows[i];
            if (previous.Window == task)
            {
                continue;
            }

            if (!changed)
            {
                _ = SendMessage(ListWindow, SetRedraw, 0, 0);
                changed = true;
            }

            rows[i] = previous with { Title = task.Title, Window = task };
            _ = SendMessage(ListWindow, DeleteString, (nuint)i, 0);
            _ = SendText(ListWindow, InsertString, (nuint)i, task.Title);
        }

        if (!changed)
        {
            return;
        }

        SelectRow(State.SelectedIndex);
        _ = SendMessage(ListWindow, SetTop, (nuint)top, 0);
        _ = SendMessage(ListWindow, SetRedraw, 1, 0);
        _ = InvalidateRect(ListWindow, 0, 0);
    }

    /// <summary>Checks that every visible row still refers to its original native window.</summary>
    /// <returns>Whether incremental updates are safe.</returns>
    private bool SameWindowOrder()
    {
        var rows = _model.Rows;
        if (rows.Count != _model.Windows.Count)
        {
            return false;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Window is not { } previous || !SamePreview(previous, _model.Windows[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Places an explicit dismiss command over the display label on the Windows page.</summary>
    private void ArrangeViewClose()
    {
        const int Width = 110;
        const int Height = 40;
        var right = _grid.Search.Right;
        MoveControl(GetDlgItem(Panel, CloseViewButton), State.Page == ShellPage.Windows
            ? PanelGrid.Box(right - Px(Width), _grid.Height - Px(Height), right, _grid.Height)
            : default);
    }
}
