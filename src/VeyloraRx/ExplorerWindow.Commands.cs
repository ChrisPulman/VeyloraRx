// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Hosts modeless file browser windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Manages one modeless browser on the desktop thread.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Routes keys for this window independently of launcher shortcuts.</summary>
        /// <param name="message">Original window message.</param>
        /// <returns>Whether the browser handled it.</returns>
        internal bool Key(in NativeMessage message)
        {
            const int AltDown = 0x104;
            if (message.Message == AltDown)
            {
                return HistoryKey((int)message.Word);
            }

            if (message.Message != KeyDown)
            {
                return false;
            }

            var key = (int)message.Word;
            return _host.KeyState(ControlKey) < 0 ? Control(key, message.Window == _list) : RegularKey(key, message.Window);
        }

        /// <summary>Invokes a navigation or view button.</summary>
        /// <param name="part">Selected command.</param>
        internal void Activate(FilePart part)
        {
            _status = string.Empty;
            switch (part)
            {
                case >= FilePart.Name and <= FilePart.Size:
                {
                    Sort(part);
                    break;
                }

                case >= FilePart.Home and <= FilePart.Drives:
                {
                    Visit(ExplorerLayout.Location(part));
                    _ = SetFocus(_edit);
                    break;
                }

                case >= FilePart.Cloud1:
                {
                    var index = part - FilePart.Cloud1;
                    if (index < _places.Length)
                    {
                        Visit(_places[index].Target);
                    }

                    break;
                }

                case >= FilePart.NewTab or FilePart.Back or FilePart.Forward:
                {
                    ChangeTab(part);
                    break;
                }

                case FilePart.Up:
                {
                    Visit(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Directory)) ?? string.Empty);
                    break;
                }

                case FilePart.Address:
                {
                    Entry("address", Directory);
                    break;
                }

                default:
                {
                    Toolbar(part);
                    break;
                }
            }
        }

        /// <summary>Visits a location in the current tab.</summary>
        /// <param name="path">Absolute directory or drive overview.</param>
        internal void Visit(string path)
        {
            _tabs.Visit(path);
            Navigate();
        }

        /// <summary>Reads a bounded native text control.</summary>
        /// <param name="handle">Edit control.</param>
        /// <returns>Current text.</returns>
        private static unsafe string ReadEdit(nint handle)
        {
            char* buffer = stackalloc char[InputLength + 1];
            var count = GetWindowText(handle, buffer, InputLength + 1);
            return new(buffer, 0, count);
        }

        /// <summary>Processes history navigation.</summary>
        /// <param name="key">Virtual key.</param>
        /// <returns>Whether a navigation command was recognized.</returns>
        private bool HistoryKey(int key)
        {
            switch (key)
            {
                case LeftKey:
                {
                    Activate(FilePart.Back);
                    break;
                }

                case RightKey:
                {
                    Activate(FilePart.Forward);
                    break;
                }

                case PreviousKey:
                {
                    Activate(FilePart.Up);
                    break;
                }

                default:
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Handles keys that do not require a modifier.</summary>
        /// <param name="key">Virtual key.</param>
        /// <param name="focus">Focused control.</param>
        /// <returns>Whether consumed.</returns>
        private bool RegularKey(int key, nint focus)
        {
            const int RenameKey = 0x71;
            const int RefreshKey = 0x74;
            switch (key)
            {
                case EnterKey when focus == _address:
                {
                    Submit();
                    break;
                }

                case EnterKey when focus == _list || focus == _edit:
                {
                    OpenSelected();
                    break;
                }

                case EscapeKey:
                {
                    FinishEntry();
                    break;
                }

                case RenameKey:
                {
                    Activate(FilePart.Rename);
                    break;
                }

                case RefreshKey:
                {
                    Activate(FilePart.Refresh);
                    break;
                }

                default:
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Routes control shortcuts while preserving native text editing.</summary>
        /// <param name="key">Virtual key.</param>
        /// <param name="list">List owns focus.</param>
        /// <returns>Whether consumed.</returns>
        private bool Control(int key, bool list)
        {
            switch (key)
            {
                case 'F':
                {
                    _ = SetFocus(_edit);
                    break;
                }

                case 'L':
                {
                    Activate(FilePart.Address);
                    break;
                }

                case 'N':
                {
                    Activate(FilePart.Actions);
                    break;
                }

                case 'T':
                {
                    Activate(FilePart.NewTab);
                    break;
                }

                case 'W':
                {
                    if (_tabs.Count == 1)
                    {
                        Dispose();
                        break;
                    }

                    Activate(FilePart.CloseTab);
                    break;
                }

                default:
                {
                    return list && TransferKey(key);
                }
            }

            return true;
        }

        /// <summary>Handles file transfer shortcuts.</summary>
        /// <param name="key">Virtual key.</param>
        /// <returns>Whether consumed.</returns>
        private bool TransferKey(int key)
        {
            switch (key)
            {
                case 'X':
                {
                    Activate(FilePart.Cut);
                    break;
                }

                case 'C':
                {
                    Activate(FilePart.Copy);
                    break;
                }

                case 'V':
                {
                    Activate(FilePart.Paste);
                    break;
                }

                default:
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Routes native notifications.</summary>
        /// <param name="id">Child ID.</param>
        /// <param name="code">Notification code.</param>
        private void Command(int id, int code)
        {
            switch (id)
            {
                case FolderList:
                {
                    _selected = Math.Max(0, (int)SendMessage(_list, Selection, 0, 0));
                    if (code == DoubleClick)
                    {
                        OpenSelected();
                    }

                    Repaint();
                    break;
                }

                case EditId when code == EditChanged:
                {
                    _filter = ReadEdit(_edit);
                    _selected = 0;
                    Request(false);
                    break;
                }

                case ActionButton:
                {
                    OpenSelected();
                    break;
                }

                case Exposure:
                {
                    _hidden = !_hidden;
                    Request(true);
                    _ = InvalidateRect(GetDlgItem(Window, Exposure), 0, 0);
                    break;
                }

                case >= (int)FilePart.Back and < (int)FilePart.End:
                {
                    Activate((FilePart)id);
                    break;
                }
            }
        }

        /// <summary>Dispatches view and file actions.</summary>
        /// <param name="part">File action.</param>
        private void Toolbar(FilePart part)
        {
            switch (part)
            {
                case FilePart.Actions:
                {
                    _ = _host.OpenExplorer(Directory);
                    break;
                }

                case FilePart.Windows:
                {
                    Launch(Directory.Length == 0 ? ExplorerPath : Directory);
                    break;
                }

                case FilePart.View:
                {
                    _compact = !_compact;
                    Resize();
                    break;
                }

                case FilePart.Details:
                {
                    _details = !_details;
                    Resize();
                    break;
                }

                case FilePart.Refresh:
                {
                    _host.RefreshLocations();
                    Request(true);
                    break;
                }

                default:
                {
                    EditFile(part);
                    break;
                }
            }
        }

        /// <summary>Changes sort order without rereading the directory.</summary>
        /// <param name="part">Header clicked.</param>
        private void Sort(FilePart part)
        {
            ReadOnlySpan<FolderOrder> columns = [FolderOrder.Name, FolderOrder.Modified, FolderOrder.Type, FolderOrder.Size];
            var order = columns[part - FilePart.Name];
            _reverse = order == _order && !_reverse;
            _order = order;
            Arrange();
            Request(false);
        }

        /// <summary>Switches tabs and traverses each tab's bounded history.</summary>
        /// <param name="part">Navigation command.</param>
        private void ChangeTab(FilePart part)
        {
            var changed = part switch
            {
                FilePart.Back => _tabs.Back(),
                FilePart.Forward => _tabs.Forward(),
                _ => ChangeActiveTab(part),
            };
            if (changed)
            {
                Navigate();
            }
        }

        /// <summary>Applies a tab strip command.</summary>
        /// <param name="part">Tab button.</param>
        /// <returns>Whether a different location is active.</returns>
        private bool ChangeActiveTab(FilePart part) => part switch
        {
            FilePart.NewTab => _tabs.Add(),
            FilePart.CloseTab => _tabs.Close(),
            _ => _tabs.Select(part - FilePart.Tab1),
        };

        /// <summary>Opens the selected folder or passes a file to Windows.</summary>
        private void OpenSelected()
        {
            var item = Selected;
            if (item.Verb == "browse")
            {
                Visit(item.Target);
            }
            else if (item.Verb == "file")
            {
                Launch(item.Target);
            }
        }

        /// <summary>Hands an explicit open request to Windows, leaving all tabs intact.</summary>
        /// <param name="path">Target path.</param>
        private void Launch(string path)
        {
            if (_host.LaunchFile(Window, path) != 0)
            {
                return;
            }

            _status = "Windows could not open the selected item.";
            Repaint();
        }

        /// <summary>Clears stale rows and starts a directory watch.</summary>
        private void Navigate()
        {
            if (Directory.Length == 0)
            {
                _host.RefreshLocations();
            }

            _selected = 0;
            _mode = string.Empty;
            _status = string.Empty;
            _filter = string.Empty;
            _view.Badges?.Retire();
            _view = new("Opening…");
            _ = SetWindowText(_edit, string.Empty);
            _ = SendMessage(_list, ResetList, 0, 0);
            Arrange();
            Request(true);
            _ = SetFocus(_list);
        }

        /// <summary>Enters a file command using the verified selection.</summary>
        /// <param name="part">File action.</param>
        private void EditFile(FilePart part)
        {
            if (Directory.Length == 0 || _host._operation is not null)
            {
                _status = "Open a folder and wait for any current operation to finish.";
                Repaint();
                return;
            }

            var row = Selected;
            if (part == FilePart.New)
            {
                Entry("new", "New folder");
            }
            else if (part == FilePart.Rename && row.Title is not null)
            {
                _renameSource = row.Target;
                Entry(RenameAction, row.Title);
            }
            else if (part == FilePart.Paste && _host._transfer.Length != 0)
            {
                _host.StartTransfer(_host._move ? "move" : "copy", _host._transfer, Directory, string.Empty);
            }
            else
            {
                CopySelection(part, row);
            }
        }

        /// <summary>Shares the selected source across browser windows and the launcher.</summary>
        /// <param name="part">File operation.</param>
        /// <param name="row">Selected row.</param>
        private void CopySelection(FilePart part, in Tile row)
        {
            if ((part == FilePart.Copy && row.Verb == "file") || (part == FilePart.Cut && row.Title is not null))
            {
                _host._move = part == FilePart.Cut;
                _host._transfer = row.Target;
                _status = $"Ready to paste   ·   {row.Title}";
            }
            else
            {
                _status = "Select a supported item or use Windows Explorer.";
            }

            Repaint();
        }

        /// <summary>Starts name or path entry without changing the folder search.</summary>
        /// <param name="mode">Address, rename or create.</param>
        /// <param name="value">Initial text.</param>
        private void Entry(string mode, string value)
        {
            _mode = mode;
            ArrangeEntry();
            _ = SetWindowText(_address, value);
            _ = SetFocus(_address);
            _ = SendMessage(_address, SetCaret, 0, -1);
        }

        /// <summary>Submits the typed location or an explicit file operation.</summary>
        private void Submit()
        {
            var value = ReadEdit(_address);
            if (_mode == "address")
            {
                if (Path.IsPathFullyQualified(value))
                {
                    Visit(value);
                    return;
                }

                _status = "Enter an absolute folder path.";
            }
            else
            {
                _host.StartTransfer(_mode, _renameSource, Directory, value);
            }

            FinishEntry();
        }

        /// <summary>Restores the navigation controls and list focus.</summary>
        private void FinishEntry()
        {
            _mode = string.Empty;
            ArrangeEntry();
            _ = SetFocus(_list);
            Repaint();
        }
    }
}
