// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Clipboard;

/// <summary>Session notification registration operations.</summary>
internal interface ISessionNotificationNative
{
    /// <summary>Determines whether the current session is positively known to be active and unlocked.</summary>
    /// <returns>Whether retention can start safely.</returns>
    bool IsSessionUnlocked();

    /// <summary>Registers notifications for this window's session.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>Whether registration succeeded.</returns>
    bool Register(nint window);

    /// <summary>Releases registration before destroying the window.</summary>
    /// <param name="window">The registered window.</param>
    void Unregister(nint window);
}
