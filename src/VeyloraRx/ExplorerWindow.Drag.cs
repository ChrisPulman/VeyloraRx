// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Shares the OLE drag boundary across Explorer windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Gets the shell drop operation for file icons.</summary>
    internal Func<string[], bool, FileDragSource, string> DragFiles { get; init; } = FileDrag.Start;

    /// <summary>Tracks a press in the icon gutter without changing native range gestures.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Left mouse press in the file list.</summary>
        private const uint LeftDown = 0x0201;

        /// <summary>Right mouse press in the file list.</summary>
        private const uint RightDown = 0x0204;

        /// <summary>Mouse button mask for a destination choice.</summary>
        private const uint RightButton = 2;

        /// <summary>Modal operation owned by this window, independent of the pressed row.</summary>
        private FileDragSource? _activeDrag;

        /// <summary>Row held until drag, click or loss of capture.</summary>
        private int _dragRow = -1;

        /// <summary>Shortcut intent captured at mouse down for the entire gesture.</summary>
        private bool _dragLink;

        /// <summary>Tracks right-button capture independently of the current modifiers.</summary>
        private bool _dragRight;

        /// <summary>Origin in frame coordinates.</summary>
        private long _dragOrigin;

        /// <summary>Stops pending and modal drags on shutdown, session change or Reveal.</summary>
        internal void InterruptDrag()
        {
            _activeDrag?.Cancel();
            CancelDrag();
        }

        /// <summary>Releases only capture held for this file gesture.</summary>
        internal void CancelDrag()
        {
            if (_dragRow < 0)
            {
                return;
            }

            _dragRow = -1;
            _ = ReleaseCapture();
        }

        /// <summary>Expands signed mouse message coordinates into a native POINT.</summary>
        /// <param name="data">Packed signed shorts.</param>
        /// <returns>Two signed client coordinates.</returns>
        private static long ClientPoint(nint data)
        {
            const int WordBits = 16;
            const int CoordinateBits = 32;
            return (uint)(int)(short)data | ((long)(short)(data >> WordBits) << CoordinateBits);
        }

        /// <summary>Rejects other controls and nested drags during the OLE loop.</summary>
        /// <param name="window">Input target.</param>
        /// <returns>Whether the file list accepts a new press.</returns>
        private bool CanStartDrag(nint window) => window == _list && _activeDrag is null && _canDrag;

        /// <summary>Converts list coordinates to the current column.</summary>
        /// <param name="x">Horizontal position.</param>
        /// <returns>Offset inside a cell.</returns>
        private int CellX(int x) => ColumnWidth == 0 ? x : x % ColumnWidth;

        /// <summary>Limits both buttons to the icon gutter in the current projection.</summary>
        /// <param name="x">List client coordinate.</param>
        /// <param name="row">Virtual list index.</param>
        /// <returns>Whether an icon was pressed.</returns>
        private bool IsDragIcon(int x, int row)
        {
            if (ColumnWidth > 0)
            {
                var center = ColumnWidth >> 1;
                var radius = _colors.Scale(_rows.IconSize) >> 1;
                return Math.Abs(CellX(x) - center) <= radius && (uint)row < (uint)_view.Count;
            }

            var gutter = _checks ? _colors.CheckEdge : 0;
            return x >= gutter && x < _colors.IconEdge(_rows.Large) + gutter && (uint)row < (uint)_view.Count;
        }

        /// <summary>Preserves a batch when pressing one of its icons.</summary>
        /// <param name="message">Icon press in list coordinates.</param>
        /// <returns>Whether the browser owns the gesture.</returns>
        private bool ArmDrag(in NativeMessage message)
        {
            const int Alt = 0x12;
            const uint GetSelected = 0x187;
            const nuint LeftControlShift = 0x0001 | 0x0008 | 0x0004;
            var right = message.Message == RightDown;
            if (!CanStartDrag(message.Window) || (right ? message.Word != RightButton : message.Word is not (1 or LeftControlShift)))
            {
                return false;
            }

            var point = ClientPoint(message.Data);
            var row = RowAtPoint(point);
            if (!IsDragIcon((int)point, row))
            {
                return false;
            }

            _ = SetFocus(_list);
            if (SendMessage(_list, GetSelected, (nuint)row, 0) <= 0)
            {
                SelectFileRow(_list, row);
                SyncSelection();
                Repaint();
            }

            _ = MapWindowPoints(_list, Window, ref point, 1);
            _dragRight = right;
            _dragLink = !right && (message.Word == LeftControlShift || _host.KeyState(Alt) < 0);
            _dragOrigin = point;
            _dragRow = row;
            _ = SetCapture(Window);
            return true;
        }

        /// <summary>Handles the frame's capture until the gesture ends.</summary>
        /// <param name="message">Window message.</param>
        /// <param name="word">Mouse buttons.</param>
        /// <param name="data">Client point.</param>
        /// <returns>Whether the input was handled.</returns>
        private bool DragMessage(uint message, nuint word, nint data)
        {
            switch (message)
            {
                case 0x0215:
                {
                    _dragRow = -1;
                    return true;
                }

                case 0x001F:
                {
                    CancelDrag();
                    return true;
                }

                case 0x0200:
                {
                    TrackDrag(word, data);
                    return true;
                }

                case 0x0205:
                {
                    FinishRightClick();
                    return true;
                }

                case 0x0202:
                {
                    if (_dragRight)
                    {
                        CancelDrag();
                        return true;
                    }

                    SelectFileRow(_list, _dragRow);
                    CancelDrag();
                    SyncSelection();
                    Repaint();
                    return true;
                }

                default:
                {
                    return false;
                }
            }
        }

        /// <summary>Converts an undragged icon press to the normal screen-relative context request.</summary>
        private void FinishRightClick()
        {
            const int CoordinateBits = 32;
            const int WordBits = 16;
            var point = _dragOrigin;
            CancelDrag();
            if (!_dragRight)
            {
                return;
            }

            _ = MapWindowPoints(Window, 0, ref point, 1);
            BrowserContext((ushort)point | ((int)(point >> CoordinateBits) << WordBits));
        }

        /// <summary>Uses the system drag rectangle and offers a frozen selection to the shell.</summary>
        /// <param name="word">Mouse button flags.</param>
        /// <param name="data">Frame client position.</param>
        private void TrackDrag(nuint word, nint data)
        {
            const int Horizontal = 68;
            const int Vertical = 69;
            const int CoordinateBits = 32;
            const uint MouseButtons = 3;
            if ((word & MouseButtons) != (_dragRight ? RightButton : 1U) || !_canDrag)
            {
                CancelDrag();
                return;
            }

            var point = ClientPoint(data);
            if (Math.Abs((int)point - (int)_dragOrigin) < GetSystemMetrics(Horizontal)
                && Math.Abs((int)(point >> CoordinateBits) - (int)(_dragOrigin >> CoordinateBits)) < GetSystemMetrics(Vertical))
            {
                return;
            }

            CancelDrag();
            if (_host.CheckFileReveal())
            {
                return;
            }

            var paths = CapturePaths(_list, _view, SelectionCount, _view.IsIndexed);
            var source = new FileDragSource(_host.RevealRequest, _dragRight);
            _activeDrag = source;
            string status;
            try
            {
                status = _host.DragFiles(paths, _dragLink, source);
            }
            finally
            {
                source.Cancel();
                _activeDrag = null;
            }

            _ = _host.CheckFileReveal();
            if (_owner.IsClosed)
            {
                return;
            }

            _status = status;
            Repaint();
        }
    }
}
