// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;

namespace VeyloraRx;

/// <summary>Composes one live preview in the selected window's detail card.</summary>
internal sealed partial class Desktop
{
    /// <summary>Owns a single DWM registration, never a copy of the source pixels.</summary>
    private readonly WindowPreview _preview = new();

    /// <summary>Indicates when the detail card needs to leave space for live content.</summary>
    private bool _showingPreview;

    /// <summary>Gets the native presentation boundary for the current UI thread.</summary>
    internal Func<nint, nint, DisplayBounds, bool> ShowThumbnail { get; init; }

    /// <summary>Uses only verified current-desktop windows and an observed unlocked session.</summary>
    private void UpdatePreview()
    {
        var row = CurrentRow;
        var card = _grid.Detail;
        if (!State.IsOpen || card.Right == 0 || row.Verb != WindowVerb || row.Window is not { } task || !_model.History.IsSessionAvailable || !CanPreview(task))
        {
            HidePreview();
            return;
        }

        const int MarginPixels = 12;
        var padding = Px(MarginPixels);
        var bounds = new DisplayBounds(card.Left + padding, card.Top + padding, card.Right - padding, card.Top + _palette.IllustrationHeight(card));
        _showingPreview = ShowThumbnail(Panel, (nint)task.Handle, bounds);
    }

    /// <summary>Rejects unknown lifetimes, stale handles and other virtual desktops.</summary>
    /// <param name="task">Window selected from the current snapshot.</param>
    /// <returns>Whether to request a compositor thumbnail.</returns>
    private bool CanPreview(Windows.WindowItem task) => task.ThreadId != 0 && task.ProcessStartTime > 0
        && _tasks.IsCurrent(task) && _desktops.IsKnownCurrent((nint)task.Handle);

    /// <summary>Withdraws the registration before leaving a result or a session.</summary>
    private void HidePreview()
    {
        if (!_showingPreview)
        {
            return;
        }

        _showingPreview = false;
        _preview.Hide();
    }
}
