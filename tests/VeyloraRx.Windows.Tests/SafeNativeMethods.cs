// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Declares test-only desktop and window lifetime calls.</summary>
internal static partial class SafeNativeMethods
{
    /// <summary>Creates a desktop without activating it.</summary>
    /// <param name="name">The unique desktop name.</param>
    /// <param name="device">The reserved device.</param>
    /// <param name="mode">The reserved display mode.</param>
    /// <param name="flags">The creation flags.</param>
    /// <param name="access">The requested desktop rights.</param>
    /// <param name="security">The inherited security descriptor.</param>
    /// <returns>The owned desktop handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    /// <summary>Attaches this test thread to a desktop without activating that desktop.</summary>
    /// <param name="desktop">The desktop handle.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int SetThreadDesktop(nint desktop);

    /// <summary>Reads the borrowed original desktop.</summary>
    /// <param name="thread">The current thread identifier.</param>
    /// <returns>The borrowed desktop handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetThreadDesktop(uint thread);

    /// <summary>Reads this test thread's identity.</summary>
    /// <returns>The current native thread identifier.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial uint GetCurrentThreadId();

    /// <summary>Creates a test window on the calling thread.</summary>
    /// <param name="extendedStyle">The extended style.</param>
    /// <param name="className">The predefined control class.</param>
    /// <param name="caption">The test caption.</param>
    /// <param name="style">The invisible initial style.</param>
    /// <param name="x">The initial horizontal position.</param>
    /// <param name="y">The initial vertical position.</param>
    /// <param name="width">The initial width.</param>
    /// <param name="height">The initial height.</param>
    /// <param name="parent">The null owner.</param>
    /// <param name="menu">The null menu.</param>
    /// <param name="instance">The predefined-class instance.</param>
    /// <param name="parameter">The null creation parameter.</param>
    /// <returns>The owned private window handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateWindowExW(
        uint extendedStyle, string className, string caption, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    /// <summary>Destroys the private owned window.</summary>
    /// <param name="window">The owned window.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int DestroyWindow(nint window);

    /// <summary>Closes the owned private desktop.</summary>
    /// <param name="desktop">The owned desktop handle.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int CloseDesktop(nint desktop);
}
