// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>OLE and pointer operations for outbound drag gestures.</summary>
internal static partial class NativeMethods
{
    /// <summary>Executes the shell drag loop.</summary>
    /// <param name="window">Drag image window.</param>
    /// <param name="data">Borrowed data object.</param>
    /// <param name="source">Drop source.</param>
    /// <param name="allowed">Allowed effects.</param>
    /// <param name="effect">Chosen effect.</param>
    /// <returns>Drag status.</returns>
    [LibraryImport("shell32.dll")]
    internal static partial int SHDoDragDrop(nint window, nint data, nint source, uint allowed, out uint effect);

    /// <summary>Acquires OLE on the source thread.</summary>
    /// <param name="reserved">Must be null.</param>
    /// <returns>Initialization status.</returns>
    [LibraryImport("ole32.dll")]
    internal static partial int OleInitialize(nint reserved);

    /// <summary>Balances successful OLE initialization.</summary>
    [LibraryImport("ole32.dll")]
    internal static partial void OleUninitialize();

    /// <summary>Captures mouse messages while waiting for drag intent.</summary>
    /// <param name="window">Browser frame.</param>
    /// <returns>Previous capture.</returns>
    [LibraryImport("user32.dll")]
    internal static partial nint SetCapture(nint window);

    /// <summary>Ends mouse capture before entering OLE.</summary>
    /// <returns>Nonzero for success.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int ReleaseCapture();
}
