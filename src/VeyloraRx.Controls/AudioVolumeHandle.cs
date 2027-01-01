// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Controls;

/// <summary>Releases the endpoint reference, with a finalizer fallback for an abandoned owner.</summary>
internal sealed class AudioVolumeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>Initializes a new instance of the <see cref="AudioVolumeHandle"/> class.</summary>
    /// <param name="pointer">The owned COM interface.</param>
    internal AudioVolumeHandle(nint pointer)
        : base(true) => SetHandle(pointer);

    /// <summary>Acquires a counted reference before exposing the native interface.</summary>
    /// <returns>The interface, which requires a matching DangerousRelease in finally.</returns>
    internal nint Acquire()
    {
        var added = false;
        DangerousAddRef(ref added);
        return handle;
    }

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        AudioEndpoint.Release(handle);
        return true;
    }
}
