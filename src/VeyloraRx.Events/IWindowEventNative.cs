// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Events;

/// <summary>Native operations used by the listener.</summary>
internal interface IWindowEventNative
{
    /// <summary>Installs a hook.</summary>
    /// <param name="minimum">The first event.</param>
    /// <param name="maximum">The last event.</param>
    /// <param name="callback">The callback.</param>
    /// <returns>The hook handle.</returns>
    nint Hook(uint minimum, uint maximum, WinEventCallback callback);

    /// <summary>Removes a hook.</summary>
    /// <param name="hook">The hook handle.</param>
    void Unhook(nint hook);

    /// <summary>Posts a notification.</summary>
    /// <param name="window">The destination window.</param>
    /// <param name="message">The notification message.</param>
    /// <returns>Whether the message was posted.</returns>
    bool Post(nint window, uint message);
}
