// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>DWM native entry points.</summary>
internal static partial class NativeMethods
{
    /// <summary>Registers a native thumbnail.</summary>
    /// <param name="destination">Destination.</param>
    /// <param name="source">Source.</param>
    /// <param name="thumbnail">Thumbnail.</param>
    /// <returns>HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);

    /// <summary>Queries native size.</summary>
    /// <param name="thumbnail">Thumbnail.</param>
    /// <param name="size">Size.</param>
    /// <returns>HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmQueryThumbnailSourceSize(nint thumbnail, out ThumbnailSize size);

    /// <summary>Updates native properties.</summary>
    /// <param name="thumbnail">Thumbnail.</param>
    /// <param name="properties">Properties.</param>
    /// <returns>HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmUpdateThumbnailProperties(nint thumbnail, in ThumbnailProperties properties);

    /// <summary>Unregisters native thumbnail.</summary>
    /// <param name="thumbnail">Thumbnail.</param>
    /// <returns>HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmUnregisterThumbnail(nint thumbnail);
}
