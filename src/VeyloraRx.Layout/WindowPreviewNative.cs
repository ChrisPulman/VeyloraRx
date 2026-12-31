// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Direct AOT-compatible system DWM adapter.</summary>
[System.Diagnostics.DebuggerDisplay("DWM preview adapter")]
internal sealed class WindowPreviewNative : IWindowPreviewNative
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Register(nint destination, nint source, out nint thumbnail) => NativeMethods.DwmRegisterThumbnail(destination, source, out thumbnail);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int QuerySize(nint thumbnail, out ThumbnailSize size) => NativeMethods.DwmQueryThumbnailSourceSize(thumbnail, out size);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Update(nint thumbnail, in ThumbnailProperties properties) => NativeMethods.DwmUpdateThumbnailProperties(thumbnail, in properties);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Unregister(nint thumbnail) => _ = NativeMethods.DwmUnregisterThumbnail(thumbnail);
}
