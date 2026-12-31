// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Supplies the native icon boundary.</summary>
internal interface IApplicationIconApi
{
    /// <summary>Checks window ownership.</summary>
    /// <param name="window">The identity.</param>
    /// <returns>Whether current.</returns>
    bool IsCurrent(WindowItem window);

    /// <summary>Queries a borrowed window icon.</summary>
    /// <param name="window">The window.</param>
    /// <param name="kind">The selector.</param>
    /// <returns>The borrowed icon.</returns>
    nint WindowIcon(nint window, int kind);

    /// <summary>Queries a borrowed class icon.</summary>
    /// <param name="window">The window.</param>
    /// <param name="index">The selector.</param>
    /// <returns>The borrowed icon.</returns>
    nint ClassIcon(nint window, int index);

    /// <summary>Copies an icon.</summary>
    /// <param name="icon">The borrowed icon.</param>
    /// <param name="pixels">The dimension.</param>
    /// <returns>The owned copy.</returns>
    nint Copy(nint icon, int pixels);

    /// <summary>Reads a local icon.</summary>
    /// <param name="path">The path.</param>
    /// <param name="pixels">The dimension.</param>
    /// <returns>The owned icon.</returns>
    nint FileIcon(string path, int pixels);

    /// <summary>Destroys an owned icon.</summary>
    /// <param name="icon">The icon.</param>
    /// <returns>Whether released.</returns>
    bool Release(nint icon);
}
