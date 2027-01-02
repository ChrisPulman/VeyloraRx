// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Hosts modeless file browser windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Uses native multi-column selection and scrolling for icon presentations.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Inactive virtual list, created only when switching between columns and rows.</summary>
        private nint _alternate;

        /// <summary>Gets the current icon column width in device pixels, or zero for rows.</summary>
        internal int ColumnWidth { get; private set; }

        /// <summary>Looks up a native item rectangle for keyboard menus and pointer validation.</summary>
        /// <param name="list">File list.</param>
        /// <param name="index">Full virtual item index.</param>
        /// <returns>List client coordinates.</returns>
        internal static unsafe NativeRect CellBounds(nint list, int index)
        {
            const uint GetItemRect = 0x198;
            NativeRect bounds = default;
            _ = SendMessage(list, GetItemRect, (nuint)index, (nint)(&bounds));
            return bounds;
        }

        /// <summary>Reconstructs full indexes from the native low word and rejects nearest-item hits in blank space.</summary>
        /// <param name="list">Grid control.</param>
        /// <param name="point">Client point.</param>
        /// <param name="first">First visible index.</param>
        /// <returns>Hit index or minus one.</returns>
        internal static int GridIndex(nint list, long point, int first)
        {
            const uint ItemFromPoint = 0x1A9;
            const int Bits = 16;
            const int CoordinateBits = 32;
            var x = (int)point;
            var y = (int)(point >> CoordinateBits);
            var hit = (int)SendMessage(list, ItemFromPoint, 0, (ushort)x | (y << Bits));
            var index = first + unchecked((ushort)(hit - first));
            var cell = CellBounds(list, index);
            return (uint)(x - cell.Left) < (uint)(cell.Right - cell.Left) && (uint)(y - cell.Top) < (uint)(cell.Bottom - cell.Top) ? index : -1;
        }

        /// <summary>Reuses one native list per orientation, with a single live selection.</summary>
        /// <param name="rows">New layout.</param>
        private void ConfigureList(ExplorerRows rows)
        {
            if ((rows.IconSize > 0) != (ColumnWidth > 0))
            {
                SwitchList(rows);
            }
            else
            {
                SetDimensions(_list, rows);
            }

            _ = InvalidateRect(_list, 0, 0);
        }

        /// <summary>Sizes the destination before restoring its scroll position.</summary>
        /// <param name="list">Native virtual list.</param>
        /// <param name="rows">Target layout.</param>
        private void SetDimensions(nint list, ExplorerRows rows)
        {
            const uint SetColumnWidth = 0x195;
            const int Margin = 56;
            const int MinimumWidth = 112;
            const int NativeLimit = 255;
            ColumnWidth = 0;
            if (rows.IconSize > 0)
            {
                ColumnWidth = _colors.Scale(Math.Max(MinimumWidth, rows.IconSize + Margin));
                _ = SendMessage(list, SetColumnWidth, (nuint)ColumnWidth, 0);
            }

            _ = SendMessage(list, ItemHeight, 0, Math.Min(NativeLimit, _colors.Scale(rows.Height)));
        }

        /// <summary>Transfers focus, selection and scroll position without rereading the directory.</summary>
        /// <param name="rows">New layout.</param>
        private void SwitchList(ExplorerRows rows)
        {
            const uint GridStyle = 0x40112B11;
            const int Inactive = 207;
            const int ControlId = -12;
            const uint GetCount = 0x18B;
            const uint SetCount = 0x1A7;
            const uint GetCaret = 0x19F;
            const uint GetAnchor = 0x19D;
            const uint GetTop = 0x18E;
            const uint SetTop = 0x197;
            const uint SetCaretIndex = 0x19E;
            const uint SetAnchor = 0x19C;
            CancelDrag();
            if (_alternate == 0)
            {
                _alternate = _host.Child(Window, Inactive, string.Empty, "ListBox", GridStyle);
            }

            var focus = GetFocus() == _list;
            var indexes = _host.SelectionBuffer(SelectionCount);
            var selected = ReadIndexes(_list, indexes);
            var area = _layout.Results;
            Place(_alternate, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
            SetDimensions(_alternate, rows);
            _ = SendMessage(_alternate, SetCount, (nuint)SendMessage(_list, GetCount, 0, 0), 0);
            RestoreRanges(_alternate, selected);

            _ = SendMessage(_alternate, SetCaretIndex, (nuint)SendMessage(_list, GetCaret, 0, 0), 0);
            _ = SendMessage(_alternate, SetAnchor, (nuint)SendMessage(_list, GetAnchor, 0, 0), 0);
            _ = SendMessage(_alternate, SetTop, (nuint)SendMessage(_list, GetTop, 0, 0), 0);
            _ = ShowWindow(_list, Hide);
            _ = SetWindowLongPtr(_list, ControlId, Inactive);
            _ = SetWindowLongPtr(_alternate, ControlId, FolderList);
            (_list, _alternate) = (_alternate, _list);
            _ = SendMessage(_alternate, ResetList, 0, 0);
            _ = ShowWindow(_list, ShowWithoutActivation);
            if (focus)
            {
                _ = SetFocus(_list);
            }
        }
    }
}
