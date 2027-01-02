// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Recovery;

/// <summary>Inspects the shell popup family without messaging the window thread synchronously.</summary>
internal static partial class NativeMethods
{
    /// <summary>Queues withdrawal of all visible shell surfaces, including secondary docks.</summary>
    /// <param name="host">Primary shell bar.</param>
    /// <param name="process">Validated host process.</param>
    internal static void WithdrawHost(nint host, int process) => _ = InspectSurfaces(host, process, true);

    /// <summary>Checks whether the verified host still has a visible shell popup.</summary>
    /// <param name="host">Primary shell bar.</param>
    /// <param name="process">Validated host process.</param>
    /// <returns>True after the original host disappears or all shell surfaces are hidden.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HostWithdrawn(nint host, int process) => InspectSurfaces(host, process, false);

    /// <summary>Requests the front of the existing Z-order band without changing visibility or focus.</summary>
    /// <param name="window">Revalidated original Explorer taskbar.</param>
    internal static void RaiseVisible(nint window)
    {
        const uint NoSize = 0x0001;
        const uint NoMove = 0x0002;
        const uint NoActivate = 0x0010;
        const uint NoOwnerChange = 0x0200;
        const uint Asynchronous = 0x4000;
        if (IsWindowVisible(window))
        {
            _ = SetWindowPos(window, 0, 0, 0, 0, 0, NoSize | NoMove | NoActivate | NoOwnerChange | Asynchronous);
        }
    }

    /// <summary>Passes a stack context only for the synchronous enumeration lifetime.</summary>
    /// <param name="host">Primary shell bar.</param>
    /// <param name="process">Validated host process.</param>
    /// <param name="hide">Request asynchronous hides instead of checking completion.</param>
    /// <returns>Whether the enumeration completed without a visible obstruction.</returns>
    private static unsafe bool InspectSurfaces(nint host, int process, bool hide)
    {
        var thread = GetWindowThreadProcessId(host, out var owner);
        if (owner != (uint)process)
        {
            return true;
        }

        var state = new SurfaceInspection(host, process, hide);
        return EnumThreadWindows(thread, &InspectSurface, (nint)(&state)) != 0;
    }

    /// <summary>Filters by root ownership and shell class, leaving independent windows alone.</summary>
    /// <param name="window">One non-child window on the host thread.</param>
    /// <param name="data">Borrowed enumeration context.</param>
    /// <returns>Zero to stop verification at the first visible shell surface.</returns>
    [UnmanagedCallersOnly]
    private static unsafe int InspectSurface(nint window, nint data)
    {
        const uint RootOwner = 3;
        var state = (SurfaceInspection*)data;
        if (GetAncestor(window, RootOwner) != state->Host || !IsWindowVisible(window))
        {
            return 1;
        }

        char* name = stackalloc char[RecoveryConstants.ClassNameCharacters];
        var length = GetClassName(window, name, RecoveryConstants.ClassNameCharacters);
        if (!new ReadOnlySpan<char>(name, length).Equals("Static", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (!state->Hide)
        {
            return 0;
        }

        HideOwnedWindow(window, state->Process);
        return 1;
    }

    /// <summary>Requests an asynchronous change to taskbar stacking order.</summary>
    /// <param name="window">Original taskbar.</param>
    /// <param name="after">Zero for HWND_TOP in the existing band.</param>
    /// <param name="x">Unused position.</param>
    /// <param name="y">Unused vertical coordinate.</param>
    /// <param name="width">Unused width.</param>
    /// <param name="height">Unused height.</param>
    /// <param name="flags">Asynchronous placement flags.</param>
    /// <returns>Nonzero if Windows accepted the request.</returns>
    [LibraryImport("user32.dll")]
    private static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Enumerates top-level windows of the verified host thread.</summary>
    /// <param name="thread">Host thread identifier.</param>
    /// <param name="callback">Synchronous visitor.</param>
    /// <param name="data">Stack context.</param>
    /// <returns>Nonzero when enumeration finishes.</returns>
    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumThreadWindows(uint thread, delegate* unmanaged<nint, nint, int> callback, nint data);

    /// <summary>Resolves a popup's root owner.</summary>
    /// <param name="window">Candidate popup.</param>
    /// <param name="flags">Ancestor relationship.</param>
    /// <returns>The owning window.</returns>
    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    /// <summary>Captures the trusted root, its owner and the requested operation.</summary>
    /// <param name="host">Primary bar handle.</param>
    /// <param name="process">Verified owner.</param>
    /// <param name="hide">Whether to request withdrawal.</param>
    private readonly struct SurfaceInspection(nint host, int process, bool hide)
    {
        /// <summary>Gets the primary bar handle.</summary>
        internal nint Host { get; } = host;

        /// <summary>Gets the verified owner process ID.</summary>
        internal int Process { get; } = process;

        /// <summary>Gets whether to request withdrawal.</summary>
        internal bool Hide { get; } = hide;
    }
}
