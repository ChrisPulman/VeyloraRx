// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Transient menu ownership on the desktop thread.</summary>
internal static partial class NativeMethods
{
    /// <summary>Ends menu tracking on the calling desktop thread.</summary>
    /// <returns>Nonzero if Windows ended a menu.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int EndMenu();

    /// <summary>Creates an unattached menu.</summary>
    /// <returns>Owned handle or zero.</returns>
    [LibraryImport("user32.dll")]
    internal static partial nint CreatePopupMenu();

    /// <summary>Releases an unattached menu.</summary>
    /// <param name="menu">Owned handle.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int DestroyMenu(nint menu);

    /// <summary>Adds a command to an owned popup.</summary>
    /// <param name="menu">Popup handle.</param>
    /// <param name="flags">Item state.</param>
    /// <param name="id">Command identifier.</param>
    /// <param name="label">Accessible command text.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int AppendMenu(nint menu, uint flags, nuint id, string label);

    /// <summary>Reads the native command state while the menu is still owned.</summary>
    /// <param name="menu">Popup handle.</param>
    /// <param name="command">Command identifier.</param>
    /// <param name="flags">Lookup by command.</param>
    /// <returns>Menu flags or all bits set for a missing command.</returns>
    [LibraryImport("user32.dll")]
    internal static partial uint GetMenuState(nint menu, uint command, uint flags);

    /// <summary>Shows the Windows menu and returns the command directly.</summary>
    /// <param name="menu">Popup handle.</param>
    /// <param name="flags">Tracking options.</param>
    /// <param name="x">Screen column.</param>
    /// <param name="y">Screen row.</param>
    /// <param name="owner">Parent window.</param>
    /// <param name="parameters">Optional positioning data.</param>
    /// <returns>Selected command or zero.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint owner, nint parameters);
}
