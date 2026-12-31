// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Exposes the same persisted pin order to pointer and keyboard users.</summary>
internal sealed partial class Desktop
{
    /// <summary>Moves the chosen pin toward the start of the dock.</summary>
    internal const int PinEarlierButton = 110;

    /// <summary>Moves the chosen pin toward the end of the dock.</summary>
    internal const int PinLaterButton = 111;

    /// <summary>Stores a panel-owned button created only when there are pins to reorder.</summary>
    private nint _pinEarlier;

    /// <summary>Stores the accompanying move button.</summary>
    private nint _pinLater;

    /// <summary>Places named reorder actions after the results heading and before paging.</summary>
    private void ArrangePinActions()
    {
        const int LabelSpace = 84;
        const int CountSpace = 36;
        const int Width = 36;
        var left = _grid.Results.Left + Px(LabelSpace);
        var middle = left + Px(Width);
        var right = middle + Px(Width);
        if (State.Page != ShellPage.Pins || _model.Settings.Pins.Length < Two || right + Px(CountSpace) > _grid.PreviousPage.Left)
        {
            if (_pinEarlier != 0)
            {
                _ = ShowWindow(_pinEarlier, Hide);
                _ = ShowWindow(_pinLater, Hide);
            }

            return;
        }

        if (_pinEarlier == 0)
        {
            _pinEarlier = Child(Panel, PinEarlierButton, "Move pin up");
            _pinLater = Child(Panel, PinLaterButton, "Move pin down");
        }

        var row = _grid.PreviousPage;
        MoveControl(_pinEarlier, row with { Left = left, Right = middle });
        MoveControl(_pinLater, row with { Left = middle, Right = right });
        UpdatePinActions();
    }

    /// <summary>Checks the persisted position because the launcher can show a filtered subset.</summary>
    private void UpdatePinActions()
    {
        if (_pinEarlier == 0 || State.Page != ShellPage.Pins)
        {
            return;
        }

        var pins = _model.Settings.Pins;
        var position = Array.IndexOf(pins, CurrentRow.Target);
        _ = EnableWindow(_pinEarlier, position > 0 ? 1 : 0);
        _ = EnableWindow(_pinLater, position >= 0 && position < pins.Length - 1 ? 1 : 0);
    }

    /// <summary>Only accepts a current launch row on the pins page.</summary>
    /// <param name="id">The requested move action.</param>
    private void MovePin(int id)
    {
        if (State.Page != ShellPage.Pins || CurrentRow.Verb != LaunchVerb)
        {
            return;
        }

        EditSelection(CurrentRow, false, id == PinEarlierButton ? -1 : 1);
        _ = SetFocus(Edit);
    }
}
