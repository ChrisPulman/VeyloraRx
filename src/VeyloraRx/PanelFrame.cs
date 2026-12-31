// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns one GDI frame and its compatible device context across repaints.</summary>
[System.Diagnostics.DebuggerDisplay("{Width} × {Height}")]
internal sealed class PanelFrame : IDisposable
{
    /// <summary>Compatible DC owning the selected bitmap.</summary>
    private readonly FrameContext _context;

    /// <summary>Bitmap detached and deleted when the display size changes.</summary>
    private readonly FrameBitmap _bitmap;

    /// <summary>Initializes a new instance of the <see cref="PanelFrame"/> class.</summary>
    /// <param name="dc">Destination device context.</param>
    /// <param name="width">Client width.</param>
    /// <param name="height">Client height.</param>
    internal PanelFrame(nint dc, int width, int height)
    {
        Width = width;
        Height = height;
        _context = new(CreateCompatibleDC(dc));
        _bitmap = new(CreateCompatibleBitmap(dc, width, height));
        if (SelectObject(_context.Device, _bitmap.Image) == 0)
        {
            Dispose();
        }
    }

    /// <summary>Gets the width of the retained frame.</summary>
    internal int Width { get; }

    /// <summary>Gets the height of the retained frame.</summary>
    internal int Height { get; }

    /// <summary>Gets a live context or zero for direct drawing.</summary>
    internal nint Context => _context.IsClosed ? 0 : _context.Device;

    /// <inheritdoc/>
    public void Dispose()
    {
        _context.Dispose();
        _bitmap.Dispose();
    }

    /// <summary>Owns a memory device context and its object selections.</summary>
    private sealed class FrameContext : SafeHandleZeroOrMinusOneIsInvalid
    {
        /// <summary>Initializes a new instance of the <see cref="FrameContext"/> class.</summary>
        /// <param name="context">Newly created compatible device context.</param>
        internal FrameContext(nint context)
            : base(true) => SetHandle(context);

        /// <summary>Gets the memory device context.</summary>
        internal nint Device => handle;

        /// <inheritdoc/>
        protected override bool ReleaseHandle() => DeleteDC(handle) != 0;
    }

    /// <summary>Releases the bitmap after its device context is gone.</summary>
    private sealed class FrameBitmap : SafeHandleZeroOrMinusOneIsInvalid
    {
        /// <summary>Initializes a new instance of the <see cref="FrameBitmap"/> class.</summary>
        /// <param name="bitmap">A newly created GDI bitmap.</param>
        internal FrameBitmap(nint bitmap)
            : base(true) => SetHandle(bitmap);

        /// <summary>Gets the bitmap for selection into the frame.</summary>
        internal nint Image => handle;

        /// <inheritdoc/>
        protected override bool ReleaseHandle() => DeleteObject(handle) != 0;
    }
}
