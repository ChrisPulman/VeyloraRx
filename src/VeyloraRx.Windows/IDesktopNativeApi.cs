// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines native virtual desktop and input calls.</summary>
internal interface IDesktopNativeApi
{
    /// <summary>Initializes a balanced STA COM reference.</summary>
    /// <returns>The initialization HRESULT.</returns>
    int InitializeApartment();

    /// <summary>Creates the documented virtual desktop manager.</summary>
    /// <param name="manager">The owned interface pointer.</param>
    /// <returns>The activation HRESULT.</returns>
    int CreateManager(out nint manager);

    /// <summary>Queries current-desktop membership.</summary>
    /// <param name="manager">The interface pointer.</param>
    /// <param name="window">The target window.</param>
    /// <param name="current">The native Boolean result.</param>
    /// <returns>The query HRESULT.</returns>
    int IsCurrent(nint manager, nint window, out int current);

    /// <summary>Reads the documented desktop identity.</summary>
    /// <param name="manager">The interface pointer.</param>
    /// <param name="window">The target window.</param>
    /// <param name="desktop">The desktop identity.</param>
    /// <returns>The query HRESULT.</returns>
    int GetDesktop(nint manager, nint window, out Guid desktop);

    /// <summary>Moves a window owned by this process.</summary>
    /// <param name="manager">The interface pointer.</param>
    /// <param name="window">The owned target window.</param>
    /// <param name="desktop">The known destination identity.</param>
    /// <returns>The move HRESULT.</returns>
    int Move(nint manager, nint window, in Guid desktop);

    /// <summary>Releases the interface pointer.</summary>
    /// <param name="manager">The owned interface pointer.</param>
    void Release(nint manager);

    /// <summary>Balances successful COM initialization.</summary>
    void UninitializeApartment();

    /// <summary>Reads current physical key state.</summary>
    /// <param name="key">The virtual key code.</param>
    /// <returns>The asynchronous key state.</returns>
    short KeyState(int key);

    /// <summary>Inserts keyboard events without replay.</summary>
    /// <param name="keys">The events to insert.</param>
    /// <returns>The number of accepted events.</returns>
    uint SendInputs(ReadOnlySpan<DesktopKey> keys);

    /// <summary>Reads window ownership.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>The owning process identifier.</returns>
    uint GetProcessId(nint window);
}
