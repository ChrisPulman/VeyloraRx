// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Owns one copied or extracted native icon.</summary>
[System.Diagnostics.DebuggerDisplay("Application icon {handle}")]
internal sealed class ApplicationIcon : SafeHandle
{
    /// <summary>Releases the owned handle.</summary>
    private readonly Func<nint, bool> _release;

    /// <summary>Initializes a new instance of the <see cref="ApplicationIcon"/> class.</summary>
    /// <param name="ownedHandle">The owned native icon.</param>
    /// <param name="release">The release operation.</param>
    internal ApplicationIcon(nint ownedHandle, Func<nint, bool> release)
        : base(0, true)
    {
        _release = release;
        SetHandle(ownedHandle);
    }

    /// <inheritdoc />
    public override bool IsInvalid => handle == 0;

    /// <inheritdoc />
    protected override bool ReleaseHandle() => _release(handle);
}
