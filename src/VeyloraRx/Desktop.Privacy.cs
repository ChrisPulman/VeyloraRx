// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Handles local edits, repeat protection and the session privacy boundary.</summary>
internal sealed partial class Desktop
{
    /// <summary>Rejects held action keys while preserving typing and repeated list navigation.</summary>
    /// <param name="message">The key-down message.</param>
    /// <returns>Whether the message is a repeated action.</returns>
    private bool IsRepeatedAction(in NativeMessage message) =>
        (message.Data & 0x40000000) != 0 && (message.Word is EnterKey or EscapeKey
            || (message.Word == DeleteKey && GetFocus() == ListWindow)
            || (message.Word is ShortcutGuide.Pin or ShortcutGuide.Group or ShortcutGuide.Snap && KeyState(ControlKey) < 0));

    /// <summary>Clears both managed rows and native control contents on session transitions.</summary>
    /// <param name="reason">The Windows session event.</param>
    private void SessionChanged(nuint reason)
    {
        const nuint SessionLock = 7;
        _sessionLocked |= reason == SessionLock;
        try
        {
            ClearSessionData(reason);
        }
        finally
        {
            if (_sessionLocked || _recovery.IsActive || _activationRequest is not null)
            {
                Reveal();
            }
        }

        _sessionLocked &= !_model.History.IsSessionAvailable;
    }

    /// <summary>Clears session-owned data even when no takeover is active.</summary>
    /// <param name="reason">Windows session transition.</param>
    private void ClearSessionData(nuint reason)
    {
        CancelFileInput();
        _consumed = 0;
        _removal = null;
        _sessions!.HandleSessionChange(reason);
        _icons.Clear();
        _directory = string.Empty;
        _transfer = [];
        _fileSelection = default;
        State.Close();
        _model.ApplicationFilter = null;
        _model.Rows.Clear();
        SetText(string.Empty);
        _ = SendMessage(Edit, 0x00CD, 0, 0);
        _ = SendMessage(ListWindow, ResetList, 0, 0);
    }

    /// <summary>Leaves an application group before closing the window switcher.</summary>
    private void Back()
    {
        if (State.Page == ShellPage.Files && _fileMode.Length != 0)
        {
            Navigate(_directory, restoreSelection: true);
            return;
        }

        if (_removal.HasValue)
        {
            CancelRemoval();
            return;
        }

        if (_model.ApplicationFilter is not null)
        {
            _model.ApplicationFilter = null;
            SetText(string.Empty);
            Refresh();
            return;
        }

        if (State.Page == ShellPage.Snap && State.Query.Length == 0)
        {
            Open(ShellPage.Windows);
            return;
        }

        State.Back();
        SetText(State.Query);
    }

    /// <summary>Offers a safe first choice after external settings changes.</summary>
    private void ShowConflict()
    {
        Open(ShellPage.Settings);
        Refresh();
    }

    /// <summary>Reorders a visible pin using the unfiltered persistent order.</summary>
    /// <param name="key">The virtual key.</param>
    /// <returns>Whether the reorder gesture was handled.</returns>
    private bool MovePinnedItem(int key)
    {
        if (State.Page != ShellPage.Pins || key is not (PreviousKey or NextKey) || KeyState(ControlKey) >= 0 || CurrentRow.Verb != LaunchVerb)
        {
            return false;
        }

        EditSelection(CurrentRow, false, key == NextKey ? 1 : -1);
        return true;
    }

    /// <summary>Swaps a pin without overwriting a competing update.</summary>
    /// <param name="target">The selected pin.</param>
    /// <param name="direction">The requested offset.</param>
    private void ShiftPin(string target, int direction)
    {
        var current = _model.Settings.Pins;
        var index = Array.IndexOf(current, target);
        var next = index + direction;
        if (index < 0 || next < 0 || next >= current.Length)
        {
            return;
        }

        var updated = (string[])current.Clone();
        (updated[next], updated[index]) = (updated[index], updated[next]);
        _model.Save(_model.Settings with { Pins = updated }, true);
        SetText(string.Empty);
        UpdateDock();
        Refresh();
        State.Select(next);
    }

    /// <summary>Handles storage failures on the keyboard path outside the window procedure.</summary>
    /// <param name="row">The target item.</param>
    /// <param name="pin">Whether to toggle a pin instead of removing an item.</param>
    /// <param name="direction">A nonzero offset for reordering pins.</param>
    private void EditSelection(in Tile row, bool pin, int direction = 0)
    {
        try
        {
            if (direction != 0)
            {
                ShiftPin(row.Target, direction);
            }
            else if (pin)
            {
                _model.TogglePin(row.Target);
                UpdateDock();
                Refresh();
            }
            else
            {
                Remove(row);
            }
        }
        catch (SettingsConflictException)
        {
            ShowConflict();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            _model.AddAlert(error.Message);
            Open(ShellPage.Notifications);
        }
    }
}
