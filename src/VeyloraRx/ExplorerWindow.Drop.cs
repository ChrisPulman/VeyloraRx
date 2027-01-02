// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Clipboard;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Receives physical file drops independently of shelf references.</summary>
internal sealed partial class Desktop
{
    /// <summary>Copies dropped items into visible folder destinations.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Tracks whether the shell can target this frame.</summary>
        private bool _acceptsDrops;

        /// <summary>Tracks file sources separately from writable destinations.</summary>
        private bool _canDrag;

        /// <summary>Maps fixed-height virtual rows without truncating the index to a 16-bit word.</summary>
        /// <param name="point">Signed list client coordinates packed into a POINT.</param>
        /// <param name="client">Visible client area excluding scroll bars.</param>
        /// <param name="first">First visible row.</param>
        /// <param name="height">Physical height of one list row.</param>
        /// <returns>The candidate row or minus one for background.</returns>
        internal static int DropIndex(long point, NativeRect client, int first, int height)
        {
            const int CoordinateBits = 32;
            var x = (int)point;
            var y = (int)(point >> CoordinateBits);
            return (uint)x >= (uint)client.Right || (uint)y >= (uint)client.Bottom || first < 0 || height <= 0
                ? -1
                : first + (y / height);
        }

        /// <summary>Advertises a target only while the displayed folder is usable.</summary>
        private void UpdateDropTarget()
        {
            var ready = !_pending && _mode.Length == 0;
            var enabled = ready && _view.Directory.Length > 0;
            _canDrag = enabled || (ready && _view.IsIndexed);
            if (_acceptsDrops == enabled)
            {
                return;
            }

            _acceptsDrops = enabled;
            DragAcceptFiles(Window, enabled ? 1 : 0);
        }

        /// <summary>Captures the target from the current tab and list scroll position before dispatching file work.</summary>
        /// <param name="point">Client coordinates relative to the frame.</param>
        /// <returns>Destination folder for this drop.</returns>
        private string DropDestination(long point)
        {
            if (_layout.DropLocation(point, _tabs, _places) is { } location)
            {
                return location;
            }

            _ = MapWindowPoints(Window, _list, ref point, 1);
            return _view.DropDirectory(RowAtPoint(point));
        }

        /// <summary>Maps a client point to a potentially scrolled virtual row.</summary>
        /// <param name="point">List client coordinates.</param>
        /// <returns>Row index before checking the current view count.</returns>
        private int RowAtPoint(long point)
        {
            const uint GetTopIndex = 0x18E;
            const uint GetItemHeight = 0x1A1;
            _ = GetClientRect(_list, out var client);
            var first = (int)SendMessage(_list, GetTopIndex, 0, 0);
            if (ColumnWidth > 0)
            {
                return GridIndex(_list, point, first);
            }

            var height = (int)SendMessage(_list, GetItemHeight, 0, 0);
            return DropIndex(point, client, first, height);
        }

        /// <summary>Consumes the native payload exactly once, even when navigation or another operation intervenes.</summary>
        /// <param name="drop">Shell-owned file list transferred by WM_DROPFILES.</param>
        private void ReceiveDrop(nint drop)
        {
            try
            {
                if (!_acceptsDrops || _host._operation is not null)
                {
                    _status = "Open a folder and wait for any current operation to finish.";
                    return;
                }

                var sources = ClipboardText.ReadDrop(drop);
                if (sources.Length == 0)
                {
                    _status = "Drop up to 1,024 files or folders with complete paths.";
                    return;
                }

                if (DragQueryPoint(drop, out var point) == 0)
                {
                    _status = "Drop inside the folder window.";
                    return;
                }

                var destination = DropDestination(point);
                if (!Path.IsPathFullyQualified(destination))
                {
                    _status = "Drop onto a folder tab, a folder shortcut or the file list.";
                    return;
                }

                _host.StartTransfer("copy", sources, destination, string.Empty);
                _status = $"Copying to {destination}…";
            }
            finally
            {
                DragFinish(drop);
                Repaint();
            }
        }
    }
}
