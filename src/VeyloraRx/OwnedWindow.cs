// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;

namespace VeyloraRx;

/// <summary>Releases a top-level window on the creating STA during normal shutdown.</summary>
internal sealed class OwnedWindow : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>Initializes a new instance of the <see cref="OwnedWindow"/> class.</summary>
    /// <param name="window">A newly created owner window.</param>
    internal OwnedWindow(nint window)
        : base(true) => SetHandle(window);

    /// <summary>Gets the HWND borrowed by the owning thread until teardown.</summary>
    internal nint Window => handle;

    /// <inheritdoc/>
    protected override bool ReleaseHandle() => NativeMethods.DestroyWindow(handle) != 0;
}
