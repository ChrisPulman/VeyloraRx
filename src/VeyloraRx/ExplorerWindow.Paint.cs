// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Hosts modeless file browser windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Manages one modeless browser on the desktop thread.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Draws a native button or a visible virtual row.</summary>
        /// <param name="item">Native paint request.</param>
        internal void Draw(in DrawRequest item)
        {
            if (item.Id == FolderList)
            {
                if (item.Index < _view.Count)
                {
                    var index = (int)item.Index;
                    var row = _view.Row(index, _rows != ExplorerRows.Tiles);
                    var columns = _rows.Wide ? default : _view.Columns(index);
                    var icon = Icon(row, index);
                    _colors.ExplorerRow(item, _layout, row, columns, icon, _rows, (_checks, _showExtensions));
                }

                return;
            }

            if (item.Id == CancelTransferButton)
            {
                _colors.Button(item, "Cancel", false);
                return;
            }

            if (item.Id == ActionButton)
            {
                _colors.Button(item, "Open", true);
                return;
            }

            var cell = item.Id == Exposure ? new ExplorerCell("Hidden files", "\uE7B3", default, _hidden, true) : _layout[(FilePart)item.Id];
            if (item.Id == (uint)FilePart.Checks)
            {
                cell = cell with { Active = _checks };
            }

            if (item.Id == (uint)FilePart.View)
            {
                cell = cell with { Icon = _rows.Glyph };
            }

            _colors.ExplorerControl(item, cell);
        }

        /// <summary>Draws the frame, status and selected metadata.</summary>
        private unsafe void Paint()
        {
            const int Buffer = 96;
            byte* paint = stackalloc byte[Buffer];
            var dc = BeginPaint(Window, paint);
            try
            {
                _ = GetClientRect(Window, out var client);
                var selected = Selected;
                var columns = selected.Title is null ? default : _view.Columns(_selected);
                var label = _status.Length == 0 ? _selectionLabel : _status;
                label = label.Length == 0 ? _view.Cue : label;
                _colors.ExplorerFrame(dc, client, _layout, label, _view.Count, _host.TransferLabel);
                if (_layout.HasDetails)
                {
                    const int MaxThumbnail = 256;
                    var preview = _pane == FilePart.Preview;
                    var pixels = Math.Min(MaxThumbnail, _colors.Scale(preview ? Palette.ExplorerArt : PreviewPixels));
                    var image = _host.FileRowIcon(selected, _view, _selected, pixels, _thumbnails);
                    _colors.ExplorerDetail(dc, _layout.Detail, selected, columns, image, preview);
                }
            }
            finally
            {
                _ = EndPaint(Window, paint);
            }
        }

        /// <summary>Shares the asynchronous host icon cache across all windows.</summary>
        /// <param name="row">Current item.</param>
        /// <param name="index">Visible projection index.</param>
        /// <returns>Already cached icon, if present.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private Windows.ApplicationIcon? Icon(in Tile row, int index)
        {
            const int Maximum = 256;
            var size = _rows.Large ? PreviewPixels : SmallPixels;
            var pixels = Math.Min(Maximum, _colors.Scale(_rows.IconSize > 0 ? _rows.IconSize : size));
            return _host.FileRowIcon(row, _view, index, pixels, _thumbnails);
        }
    }
}
