// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Appbar shell operations. Implementations must run on the owning window thread.</summary>
public interface IAppBarPlatform
{
    /// <summary>Registers a window for shell callbacks.</summary>
    /// <param name="window">Native window.</param>
    /// <param name="callbackMessage">Host-defined registered or application message.</param>
    void Register(nint window, uint callbackMessage);

    /// <summary>Negotiates and reserves a physical rectangle.</summary>
    /// <param name="window">Native window.</param>
    /// <param name="edge">Dock edge.</param>
    /// <param name="bounds">Requested rectangle.</param>
    /// <returns>Reserved rectangle.</returns>
    DisplayBounds Reserve(nint window, AppBarEdge edge, DisplayBounds bounds);

    /// <summary>Positions the host window.</summary>
    /// <param name="window">Native window.</param>
    /// <param name="bounds">Reserved rectangle.</param>
    void Move(nint window, DisplayBounds bounds);

    /// <summary>Releases a window registration.</summary>
    /// <param name="window">Native window.</param>
    void Remove(nint window);
}
