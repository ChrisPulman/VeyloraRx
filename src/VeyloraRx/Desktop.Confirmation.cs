// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Restricts destructive actions to an explicit confirmation for the original selection.</summary>
internal sealed partial class Desktop
{
    /// <summary>Maximum age of a pending destructive action.</summary>
    private const int ConfirmationLifetime = 15_000;

    /// <summary>Original row, including the observed window owner when applicable.</summary>
    private Tile? _removal;

    /// <summary>Monotonic deadline. Wall clock changes cannot extend a confirmation.</summary>
    private long _confirmUntil;

    /// <summary>Gets the preview with the active confirmation label.</summary>
    private Tile PreviewRow => CurrentRow with { ConfirmRemoval = _removal.HasValue, HasPreview = _showingPreview };

    /// <summary>Invalidates a timed-out prompt without touching the selected item.</summary>
    /// <param name="now">Monotonic time in milliseconds.</param>
    internal void ExpireConfirmation(long now)
    {
        if (_removal.HasValue && now >= _confirmUntil)
        {
            CancelRemoval();
        }
    }

    /// <summary>Rechecks the deadline and subject before dispatching the local confirmation.</summary>
    /// <param name="now">Current monotonic time.</param>
    internal void AcceptSelection(long now)
    {
        if (_removal is not { } row)
        {
            InvokeSafely(CurrentRow);
            return;
        }

        CancelRemoval();
        if (now < _confirmUntil && StillSelected(row))
        {
            EditSelection(row, false);
        }
    }

    /// <summary>Enters a confirmation step only for changes that can lose work.</summary>
    /// <param name="row">Selected result.</param>
    private void RequestRemoval(in Tile row)
    {
        if (row.Verb is not (WindowVerb or TaskVerb))
        {
            EditSelection(row, false);
            return;
        }

        _removal = row;
        _confirmUntil = Environment.TickCount64 + ConfirmationLifetime;
        SelectRow(State.SelectedIndex);
    }

    /// <summary>Tests whether the selection still describes the same plan or window.</summary>
    /// <param name="row">Original subject.</param>
    /// <returns>Whether the action is still applicable.</returns>
    private bool StillSelected(in Tile row)
    {
        var current = CurrentRow;
        return current.Verb == row.Verb && current.Target == row.Target && current.Window == row.Window;
    }

    /// <summary>Discards a pending action and restores the normal preview.</summary>
    private void CancelRemoval()
    {
        _removal = null;
        SelectRow(State.SelectedIndex);
    }
}
