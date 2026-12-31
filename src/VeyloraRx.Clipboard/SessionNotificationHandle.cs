// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>Owns a WTS registration, without owning or destroying its host window.</summary>
[DebuggerDisplay("Invalid={IsInvalid} Closed={IsClosed}")]
internal sealed class SessionNotificationHandle : SafeHandle
{
    /// <summary>The native release operations.</summary>
    private readonly ISessionNotificationNative _native;

    /// <summary>Initializes a new instance of the <see cref="SessionNotificationHandle"/> class.</summary>
    /// <param name="window">The host window.</param>
    /// <param name="native">The native operations.</param>
    internal SessionNotificationHandle(nint window, ISessionNotificationNative native)
        : base(0, true)
    {
        _native = native;
        if (window != 0 && native.Register(window))
        {
            SetHandle(window);
        }
    }

    /// <inheritdoc/>
    public override bool IsInvalid => handle == 0;

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        _native.Unregister(handle);
        return true;
    }
}
