// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Provides native window operations.</summary>
internal interface IWindowSystem
{
    /// <summary>Gets the native window value.</summary>
    long Foreground { get; }

    /// <summary>Provides window system operations.</summary>
    /// <param name="excludedWindow">The excludedWindow value.</param>
    /// <returns>The operation result.</returns>
    IReadOnlyList<WindowItem> ReadWindows(nint excludedWindow);

    /// <summary>Provides window system operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    uint GetProcessId(nint window);

    /// <summary>Provides window system operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    bool Activate(nint window);

    /// <summary>Provides window system operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    bool Minimize(nint window);

    /// <summary>Provides window system operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    bool Close(nint window);

    /// <summary>Provides window system operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="position">The position value.</param>
    /// <returns>The operation result.</returns>
    bool Snap(nint window, SnapPosition position);
}
