// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Composable DWM operations.</summary>
internal interface IWindowPreviewNative
{
    /// <summary>Registers a relationship.</summary>
    /// <param name="destination">Destination window.</param>
    /// <param name="source">Source window.</param>
    /// <param name="thumbnail">Registration.</param>
    /// <returns>HRESULT.</returns>
    int Register(nint destination, nint source, out nint thumbnail);

    /// <summary>Reads source dimensions.</summary>
    /// <param name="thumbnail">Registration.</param>
    /// <param name="size">Dimensions.</param>
    /// <returns>HRESULT.</returns>
    int QuerySize(nint thumbnail, out ThumbnailSize size);

    /// <summary>Updates a relationship.</summary>
    /// <param name="thumbnail">Registration.</param>
    /// <param name="properties">Properties.</param>
    /// <returns>HRESULT.</returns>
    int Update(nint thumbnail, in ThumbnailProperties properties);

    /// <summary>Releases a relationship.</summary>
    /// <param name="thumbnail">Registration.</param>
    void Unregister(nint thumbnail);
}
