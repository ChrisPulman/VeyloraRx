// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns the standalone file windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Projects native list selection into optional item check boxes.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Whether this window shows the selection gutter.</summary>
        private bool _checks;

        /// <summary>Gets the native button label including the current setting.</summary>
        private string CheckCaption => _checks ? "Item check boxes (on)" : "Item check boxes (off)";

        /// <summary>Changes presentation without requesting a new folder projection.</summary>
        private void ToggleChecks()
        {
            CancelDrag();
            _checks = !_checks;
            var button = GetDlgItem(Window, (int)FilePart.Checks);
            _host.Caption(button, CheckCaption);
            _ = InvalidateRect(button, 0, 0);
            _ = InvalidateRect(_list, 0, 0);
        }

        /// <summary>Gives selection priority over icon dragging inside the check box gutter.</summary>
        /// <param name="message">Incoming window input.</param>
        /// <returns>Whether the list handled this message.</returns>
        private bool ListInput(in NativeMessage message)
        {
            const uint LeftDown = 0x0201;
            return (_checks && message.Window == _list && CheckInput(message))
                || (message.Message == LeftDown && ArmDrag(message));
        }

        /// <summary>Consumes check box clicks before icon dragging and native double-click activation.</summary>
        /// <param name="message">A message targeting the file list.</param>
        /// <returns>Whether the input belongs to the check boxes.</returns>
        private bool CheckInput(in NativeMessage message)
        {
            const uint Down = 0x201;
            const uint Double = 0x203;
            const uint GetCaret = 0x19F;
            const int Repeat = 1 << 30;
            if (message.Message == KeyDown && message.Word == ' ')
            {
                if ((message.Data & Repeat) == 0)
                {
                    ToggleRow((int)SendMessage(_list, GetCaret, 0, 0));
                }

                return true;
            }

            if (message.Message is not (Down or Double) || (uint)(int)ClientPoint(message.Data) >= _colors.CheckEdge)
            {
                return false;
            }

            if (message.Message == Down)
            {
                ToggleRow(RowAtPoint(ClientPoint(message.Data)));
            }

            return true;
        }

        /// <summary>Updates one native selection bit and moves keyboard focus without clearing other rows.</summary>
        /// <param name="row">Index in the currently published projection.</param>
        private void ToggleRow(int row)
        {
            const uint GetSelected = 0x187;
            const uint Caret = 0x19E;
            const uint Anchor = 0x19C;
            if (_pending || (uint)row >= (uint)_view.Count)
            {
                return;
            }

            _ = SetFocus(_list);
            var selected = SendMessage(_list, GetSelected, (nuint)row, 0);
            _ = SendMessage(_list, SetSelection, selected == 0 ? 1U : 0U, row);
            _ = SendMessage(_list, Caret, (nuint)row, 0);
            _ = SendMessage(_list, Anchor, (nuint)row, 0);
            ReadSelection();
            _ = InvalidateRect(Window, 0, 0);
        }
    }
}
