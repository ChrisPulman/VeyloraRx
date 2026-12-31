// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Clipboard;

/// <summary>Native operations used by the clipboard transaction.</summary>
internal interface IClipboardNative
{
    /// <summary>Gets the current clipboard revision, or zero when unavailable.</summary>
    uint Sequence { get; }

    /// <summary>Invokes the Windows OpenClipboard operation.</summary>
    /// <param name="owner">The owner argument.</param>
    /// <returns>The native operation result.</returns>
    bool OpenClipboard(nint owner);

    /// <summary>Invokes the Windows CloseClipboard operation.</summary>
    /// <returns>The native operation result.</returns>
    bool CloseClipboard();

    /// <summary>Invokes the Windows EmptyClipboard operation.</summary>
    /// <returns>The native operation result.</returns>
    bool EmptyClipboard();

    /// <summary>Invokes the Windows GetClipboardData operation.</summary>
    /// <param name="format">The format argument.</param>
    /// <returns>The native operation result.</returns>
    nint GetClipboardData(uint format);

    /// <summary>Invokes the Windows SetClipboardData operation.</summary>
    /// <param name="format">The format argument.</param>
    /// <param name="memory">The memory argument.</param>
    /// <returns>The native operation result.</returns>
    nint SetClipboardData(uint format, nint memory);

    /// <summary>Invokes the Windows RegisterClipboardFormat operation.</summary>
    /// <param name="name">The name argument.</param>
    /// <returns>The native operation result.</returns>
    uint RegisterClipboardFormat(string name);

    /// <summary>Invokes the Windows IsClipboardFormatAvailable operation.</summary>
    /// <param name="format">The format argument.</param>
    /// <returns>The native operation result.</returns>
    bool IsClipboardFormatAvailable(uint format);

    /// <summary>Invokes the Windows GlobalAlloc operation.</summary>
    /// <param name="flags">The flags argument.</param>
    /// <param name="size">The size argument.</param>
    /// <returns>The native operation result.</returns>
    nint GlobalAlloc(uint flags, nuint size);

    /// <summary>Invokes the Windows GlobalFree operation.</summary>
    /// <param name="memory">The memory argument.</param>
    /// <returns>The native operation result.</returns>
    nint GlobalFree(nint memory);

    /// <summary>Invokes the Windows GlobalLock operation.</summary>
    /// <param name="memory">The memory argument.</param>
    /// <returns>The native operation result.</returns>
    nint GlobalLock(nint memory);

    /// <summary>Invokes the Windows GlobalUnlock operation.</summary>
    /// <param name="memory">The memory argument.</param>
    /// <returns>The native operation result.</returns>
    bool GlobalUnlock(nint memory);

    /// <summary>Invokes the Windows GlobalSize operation.</summary>
    /// <param name="memory">The memory argument.</param>
    /// <returns>The native operation result.</returns>
    nuint GlobalSize(nint memory);
}
