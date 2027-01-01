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
                    var row = _view.Row(index, true);
                    var content = _rows.Height == ContentHeight;
                    _colors.ExplorerRow(item, _layout, row, _view.Columns(index), Icon(row, content ? PreviewPixels : SmallPixels), content, _checks);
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
                    _colors.ExplorerDetail(dc, _layout.Detail, selected, columns, Icon(selected, PreviewPixels));
                }
            }
            finally
            {
                _ = EndPaint(Window, paint);
            }
        }

        /// <summary>Shares the asynchronous host icon cache across all windows.</summary>
        /// <param name="row">Current item.</param>
        /// <param name="size">Logical icon size.</param>
        /// <returns>Already cached icon, if present.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private Windows.ApplicationIcon? Icon(in Tile row, int size) => _host.TargetIcon(null, IconPath(row), _colors.Scale(size));
    }
}
