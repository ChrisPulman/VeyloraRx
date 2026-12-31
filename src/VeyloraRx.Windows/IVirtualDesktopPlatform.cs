// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines desktop visibility and explicit handoff operations.</summary>
internal interface IVirtualDesktopPlatform : IDisposable
{
    /// <summary>Checks visibility with a fail-open fallback.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>Whether the window may be visible.</returns>
    bool IsCurrent(nint window);

    /// <summary>Checks confirmed current-desktop membership, rejecting unavailable identity.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>Whether the desktop manager confirms the window is current.</returns>
    bool IsKnownCurrent(nint window);

    /// <summary>Inserts a documented Windows shortcut.</summary>
    /// <param name="shortcut">The requested handoff.</param>
    /// <returns>Whether every event was accepted.</returns>
    bool SendShortcut(DesktopShortcut shortcut);

    /// <summary>Follows an external desktop using only owned surfaces.</summary>
    /// <param name="shellWindow">The owned surface.</param>
    /// <param name="foreground">The external foreground window.</param>
    /// <returns>Whether the operation succeeded.</returns>
    bool Follow(nint shellWindow, nint foreground);
}
