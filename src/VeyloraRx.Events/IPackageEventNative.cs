// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Events;

/// <summary>Native Shell notification operations.</summary>
internal interface IPackageEventNative
{
    /// <summary>Retrieves the allocated known-folder identifier list.</summary>
    /// <param name="id">Virtual folder identifier.</param>
    /// <param name="folder">The allocated identifier list.</param>
    /// <returns>The HRESULT.</returns>
    int GetFolder(in Guid id, out nint folder);

    /// <summary>Registers the destination window for Shell notifications.</summary>
    /// <param name="window">The destination window.</param>
    /// <param name="message">The destination message.</param>
    /// <param name="folder">The folder identifier list.</param>
    /// <returns>The registration identifier, or zero on failure.</returns>
    uint Register(nint window, uint message, nint folder);

    /// <summary>Frees an allocated identifier list.</summary>
    /// <param name="folder">The identifier list.</param>
    void Free(nint folder);

    /// <summary>Removes a notification registration.</summary>
    /// <param name="registration">The registration identifier.</param>
    void Deregister(uint registration);

    /// <summary>Locks a shared Shell notification.</summary>
    /// <param name="word">The message word parameter.</param>
    /// <param name="data">The message data parameter.</param>
    /// <param name="events">The Shell event flags.</param>
    /// <returns>The lock handle, or zero on failure.</returns>
    nint Lock(nuint word, nint data, out int events);

    /// <summary>Releases a shared Shell notification.</summary>
    /// <param name="notification">The notification lock handle.</param>
    void Unlock(nint notification);
}
