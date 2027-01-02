// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Native invalidation for dock layout changes.</summary>
internal static partial class NativeMethods
{
    /// <summary>Invalidates a window and its descendants after a complete layout change.</summary>
    /// <param name="window">Surface to redraw.</param>
    /// <param name="bounds">Optional client rectangle.</param>
    /// <param name="region">Optional update region.</param>
    /// <param name="flags">Redraw flags.</param>
    /// <returns>Whether invalidation succeeded.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int RedrawWindow(nint window, nint bounds, nint region, uint flags);
}
