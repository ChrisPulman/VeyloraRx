// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.InteropServices.Marshalling;
using VeyloraRx.Clipboard;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Offers physical file references from the desktop STA without parsing paths or touching the clipboard.</summary>
internal static class FileDrag
{
    /// <summary>Windows drag loop with the shell-provided drop source.</summary>
    /// <param name="window">Optional drag image provider.</param>
    /// <param name="data">Borrowed data object.</param>
    /// <param name="source">Optional custom drop source.</param>
    /// <param name="allowed">Permitted effects.</param>
    /// <param name="effect">Accepted effect.</param>
    /// <returns>OLE drag status.</returns>
    internal delegate int DragLoop(nint window, nint data, nint source, uint allowed, out uint effect);

    /// <summary>Offers an Explorer selection to Windows.</summary>
    /// <param name="paths">Frozen file references.</param>
    /// <param name="link">Offer only shortcut creation.</param>
    /// <param name="source">Cancellation policy for this drag.</param>
    /// <returns>Footer feedback.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Start(string[] paths, bool link, FileDragSource source) => Start(paths, link, source, SHDoDragDrop);

    /// <summary>Runs the native drag loop while the bounded selection is owned by OLE.</summary>
    /// <param name="paths">Frozen paths in display order.</param>
    /// <param name="link">Offer only shortcut creation.</param>
    /// <param name="source">Cancellation policy for this drag.</param>
    /// <param name="loop">Windows drag operation.</param>
    /// <returns>Feedback for the Explorer footer.</returns>
    internal static string Start(string[] paths, bool link, FileDragSource source, DragLoop loop)
    {
        const int Dropped = 0x40100;
        const int Cancelled = 0x40101;
        const string Failed = "Cannot drag this selection. Try Windows Explorer.";
        if (paths.Length == 0 || OleInitialize(0) < 0)
        {
            return Failed;
        }

        try
        {
            var iid = new Guid("0000010E-0000-0000-C000-000000000046");
            var status = Windows.NativeMethods.SHCreateDataObject(0, 0, 0, 0, in iid, out var data);
            var result = Windows.ExplorerSelection.ShowData(status, data, Present);
            return result switch
            {
                Dropped => link ? "Shortcut drop accepted" : "Drop accepted",
                Cancelled => "Drag cancelled",
                _ => Failed,
            };
        }
        finally
        {
            OleUninitialize();
        }

        unsafe int Present(nint target, uint _)
        {
            const uint Copy = 1;
            const uint Link = 4;
            if (!ClipboardText.OfferFiles(target, paths, SetFiles))
            {
                return -1;
            }

            var allowed = link ? Link : Copy;
            if (source.RightButton)
            {
                allowed = Copy | Link;
            }

            var pointer = ComInterfaceMarshaller<IDropSource>.ConvertToUnmanaged(source);
            try
            {
                var result = loop(0, target, (nint)pointer, allowed, out var accepted);
                if (result != Dropped)
                {
                    return result;
                }

                if (accepted is not (Copy or Link) || (accepted & allowed) == 0)
                {
                    return Cancelled;
                }

                link = accepted == Link;
                return Dropped;
            }
            finally
            {
                ComInterfaceMarshaller<IDropSource>.Free(pointer);
            }
        }
    }

    /// <summary>Transfers the Unicode DROPFILES allocation through IDataObject.SetData.</summary>
    /// <param name="target">Borrowed shell data object.</param>
    /// <param name="memory">Movable global allocation.</param>
    /// <returns>Whether the object now owns the allocation.</returns>
    private static unsafe bool SetFiles(nint target, nint memory)
    {
        const short FileDrop = 15;
        const int SetData = 7;
        var format = new FORMATETC { cfFormat = FileDrop, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        var medium = new Storage { Type = TYMED.TYMED_HGLOBAL, Memory = memory, Release = 0 };
        var set = (delegate* unmanaged[Stdcall]<nint, FORMATETC*, Storage*, int, int>)(*(nint**)target)[SetData];
        return set(target, &format, &medium, 1) == 0;
    }

    /// <summary>Blittable STGMEDIUM with the default medium release policy.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Storage
    {
        /// <summary>Gets the storage kind.</summary>
        internal TYMED Type { get; init; }

        /// <summary>Gets the owned handle.</summary>
        internal nint Memory { get; init; }

        /// <summary>Gets the optional IUnknown release handler.</summary>
        internal nint Release { get; init; }
    }
}
