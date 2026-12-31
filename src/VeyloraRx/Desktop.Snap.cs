// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx;

/// <summary>Routes the window picker and single-window placement.</summary>
internal sealed partial class Desktop
{
    /// <summary>Control + S opens the picker for the selected window.</summary>
    private const int SnapKey = 0x53;

    /// <summary>Captures the selected identity before changing the active shell page.</summary>
    /// <param name="row">The current selection.</param>
    /// <returns>Whether the picker was opened.</returns>
    private bool OpenSnap(in Tile row)
    {
        if (row.Verb != WindowVerb || row.Window is not { } target)
        {
            return false;
        }

        _model.SnapTarget = target;
        Open(ShellPage.Snap);
        return true;
    }

    /// <summary>Applies one zone after revalidating the captured identity and workspace.</summary>
    /// <param name="layouts">Shared undo and placement service.</param>
    /// <param name="row">The selected zone.</param>
    private void PlaceWindow(Windows.WindowLayouts layouts, in Tile row)
    {
        if (layouts.Snap(row.Window!, row.Zone))
        {
            State.Close();
            return;
        }

        _model.AddAlert("Could not snap this window. Select a visible window on the current desktop and try again.");
        Open(ShellPage.Notifications);
    }
}
