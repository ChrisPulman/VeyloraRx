// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Composes one live preview in the selected window's detail card.</summary>
internal sealed partial class Desktop
{
    /// <summary>Owns a single DWM registration, never a copy of the source pixels.</summary>
    private readonly WindowPreview _preview = new();

    /// <summary>Lazy popup kept hidden until a matching completion reaches the UI thread.</summary>
    private OwnedWindow? _previewOwner;

    /// <summary>Single compositor worker with replaceable pending input.</summary>
    private PreviewWorker? _previewWorker;

    /// <summary>Window identity validated when scheduling the most recent preview.</summary>
    private Windows.WindowItem? _previewTask;

    /// <summary>Destination requested for the current source, independent of its changing caption.</summary>
    private DisplayBounds _previewBounds;

    /// <summary>Fitted popup placement relative to the moving panel.</summary>
    private DisplayBounds _placement;

    /// <summary>Indicates when the detail card needs to leave space for live content.</summary>
    private bool _showingPreview;

    /// <summary>Gets the native presentation boundary used exclusively by the worker.</summary>
    internal Func<nint, nint, DisplayBounds, DisplayBounds> ShowThumbnail { get; init; }

    /// <summary>Gets the preview surface factory on the desktop thread.</summary>
    internal Func<nint, nint> CreatePreview { get; init; } = CreatePreviewPopup;

    /// <summary>Gets the visible preview surface, or zero while hidden.</summary>
    internal nint VisiblePreview => _showingPreview ? _previewOwner!.Window : 0;

    /// <summary>Creates a hidden, nonactivating disabled top-level static window.</summary>
    /// <param name="panel">Owner on the same thread.</param>
    /// <returns>The popup handle or zero on resource exhaustion.</returns>
    private static nint CreatePreviewPopup(nint panel)
    {
        const uint NoActivateTool = 0x08000080;
        const uint DisabledPopup = 0x88000000;
        return CreateWindowEx(NoActivateTool, "Static", string.Empty, DisabledPopup, 0, 0, 0, 0, panel, 0, 0, 0);
    }

    /// <summary>Compares native lifetimes independently of title, activation and minimization.</summary>
    /// <param name="previous">Earlier snapshot.</param>
    /// <param name="current">Latest snapshot.</param>
    /// <returns>Whether the compositor source is unchanged.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool SamePreview(Windows.WindowItem previous, Windows.WindowItem current) =>
        (previous.Handle, previous.ProcessId, previous.ProcessStartTime, previous.ThreadId).Equals(
            (current.Handle, current.ProcessId, current.ProcessStartTime, current.ThreadId));

    /// <summary>Uses only verified current-desktop windows and an observed unlocked session.</summary>
    private void UpdatePreview()
    {
        var card = _grid.Detail;
        if (PreviewTarget() is not { } task)
        {
            HidePreview();
            return;
        }

        const int MarginPixels = 12;
        var padding = Px(MarginPixels);
        var bounds = new DisplayBounds(card.Left + padding, card.Top + padding, card.Right - padding, card.Top + _palette.IllustrationHeight(card));
        if (_previewWorker is null)
        {
            var window = CreatePreview(Panel);
            if (window == 0)
            {
                return;
            }

            _previewOwner = new(window);
            _previewWorker = new(window, ShowThumbnail, _preview.Dispose, Enqueue, PresentPreview);
        }

        if (_previewTask is { } previous && SamePreview(previous, task) && _previewBounds == bounds)
        {
            _previewTask = task;
            return;
        }

        ConcealPreview();
        _previewBounds = bounds;
        _previewTask = task;
        _previewWorker.Request((nint)task.Handle, bounds);
    }

    /// <summary>Resolves the selection both before dispatch and after the compositor responds.</summary>
    /// <returns>The eligible window or null when no preview is allowed.</returns>
    private Windows.WindowItem? PreviewTarget()
    {
        var row = CurrentRow;
        return State.IsOpen && _grid.Detail.Right != 0 && row.Verb == WindowVerb && row.Window is { } task
            && _model.History.IsSessionAvailable && CanPreview(task) ? task : null;
    }

    /// <summary>Rejects unknown lifetimes, stale handles and other virtual desktops.</summary>
    /// <param name="task">Window selected from the current snapshot.</param>
    /// <returns>Whether to request a compositor thumbnail.</returns>
    private bool CanPreview(Windows.WindowItem task) => task.ThreadId != 0 && task.ProcessStartTime > 0
        && _tasks.IsCurrent(task) && _desktops.IsKnownCurrent((nint)task.Handle);

    /// <summary>Validates the session and source again after an asynchronous native call.</summary>
    /// <param name="placement">Fitted rectangle within the panel.</param>
    private void PresentPreview(DisplayBounds placement)
    {
        if (PreviewTarget() is not { } current || !ReferenceEquals(_previewTask, current))
        {
            HidePreview();
            return;
        }

        _placement = placement;
        _showingPreview = true;
        PositionPreview();
        _ = InvalidateRect(Panel, 0, 0);
    }

    /// <summary>Moves the owned popup with the panel, including each motion frame.</summary>
    private void PositionPreview()
    {
        if (!_showingPreview)
        {
            return;
        }

        const int CoordinateBits = 32;
        const uint ShowPopup = 0x40;
        var origin = (long)(uint)_placement.Left | ((long)_placement.Top << CoordinateBits);
        _ = MapWindowPoints(Panel, 0, ref origin, 1);
        _showingPreview = SetWindowPos(
            _previewOwner!.Window,
            0,
            (int)origin,
            (int)(origin >> CoordinateBits),
            _placement.Right - _placement.Left,
            _placement.Bottom - _placement.Top,
            NoActivate | ShowPopup) != 0;
    }

    /// <summary>Withdraws the registration before leaving a result or a session.</summary>
    private void HidePreview()
    {
        if (_previewTask is null)
        {
            return;
        }

        ConcealPreview();
        _previewWorker!.Request(0, default);
    }

    /// <summary>Hides content immediately without waiting for the native call to return.</summary>
    private void ConcealPreview()
    {
        if (_previewTask is null)
        {
            return;
        }

        _previewTask = null;
        _showingPreview = false;
        _ = ShowWindow(_previewOwner!.Window, Hide);
    }

    /// <summary>Releases only UI-owned resources inline. Native cleanup follows any in-flight work.</summary>
    private void StopPreview()
    {
        ConcealPreview();
        if (_previewWorker is null)
        {
            _preview.Dispose();
            return;
        }

        _previewWorker.Dispose();
        _previewOwner!.Dispose();
    }
}
