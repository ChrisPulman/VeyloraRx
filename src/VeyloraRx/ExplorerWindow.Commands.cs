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
        /// <summary>Alt and Shift toggle the Details pane with this key.</summary>
        private const string DetailsPaneKey = "P";

        /// <summary>Gets the number of selected rows in this window.</summary>
        private int SelectionCount => SelectedFileCount(_list);

        /// <summary>Routes keys for this window independently of launcher shortcuts.</summary>
        /// <param name="message">Original window message.</param>
        /// <returns>Whether the browser handled it.</returns>
        internal bool Key(in NativeMessage message) =>
            message.Message == MouseWheel ? ViewWheel(message) : RouteInput(message);

        /// <summary>Invokes a navigation or view button.</summary>
        /// <param name="part">Selected command.</param>
        internal void Activate(FilePart part)
        {
            _status = string.Empty;
            switch (part)
            {
                case FilePart.Checks:
                {
                    ToggleChecks();
                    break;
                }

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

                case >= FilePart.Network:
                {
                    ActivatePlace(part);
                    break;
                }

                case >= FilePart.NewTab or FilePart.Back or FilePart.Forward:
                {
                    ChangeTab(part);
                    break;
                }

                case FilePart.Properties or FilePart.OpenWith:
                {
                    ShowItemDialog(part);
                    Repaint();
                    break;
                }

                case FilePart.Up:
                {
                    var child = Path.TrimEndingDirectorySeparator(Directory);
                    var parent = Path.GetDirectoryName(child);
                    _tabs.Visit(parent ?? string.Empty);
                    Navigate(parent is null ? null : new(Path.GetFileName(child), true, _hidden));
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

        /// <summary>Resolves an Alt gesture in the focused browser.</summary>
        /// <param name="key">Virtual key.</param>
        /// <param name="shift">Whether Shift is down.</param>
        /// <param name="list">Whether Properties has a list target.</param>
        /// <returns>The action, if assigned.</returns>
        private static FilePart? AltAction(int key, bool shift, bool list)
        {
            if (shift)
            {
                return key == DetailsPaneKey[0] ? FilePart.Details : null;
            }

            return key switch
            {
                EnterKey when list => FilePart.Properties,
                'D' => FilePart.Address,
                LeftKey => FilePart.Back,
                RightKey => FilePart.Forward,
                PreviousKey => FilePart.Up,
                _ => null,
            };
        }

        /// <summary>Handles keyboard and list input after routing wheel gestures.</summary>
        /// <param name="message">Original window message.</param>
        /// <returns>Whether the browser handled it.</returns>
        private bool RouteInput(in NativeMessage message)
        {
            if (ListInput(message))
            {
                return true;
            }

            const int AltDown = 0x104;
            if (message.Message == AltDown)
            {
                return AltShortcut(message);
            }

            if (message.Message != KeyDown)
            {
                return false;
            }

            var key = (int)message.Word;
            CancelDrag();
            if (key == EnterKey && message.Window == _list)
            {
                return OpenListKey(message.Data);
            }

            return _host.KeyState(ControlKey) < 0 ? Control(key, message) : RegularKey(key, message.Window);
        }

        /// <summary>Leaves Windows, AltGr and unassigned Shift combinations with the system.</summary>
        /// <param name="message">Native system key message.</param>
        /// <returns>Whether the window owns the shortcut.</returns>
        private bool AltShortcut(in NativeMessage message)
        {
            const int Shift = 0x10;
            const int LeftWindows = 0x5B;
            const int RightWindows = 0x5C;
            ReadOnlySpan<int> modifiers = [ControlKey, LeftWindows, RightWindows];
            foreach (var modifier in modifiers)
            {
                if (_host.KeyState(modifier) < 0)
                {
                    return false;
                }
            }

            var part = AltAction((int)message.Word, _host.KeyState(Shift) < 0, message.Window == _list);
            if (part is null)
            {
                return false;
            }

            if ((message.Data & FileRepeat) == 0)
            {
                Activate(part.Value);
            }

            return true;
        }

        /// <summary>Handles keys that do not require a modifier.</summary>
        /// <param name="key">Virtual key.</param>
        /// <param name="focus">Focused control.</param>
        /// <returns>Whether consumed.</returns>
        private bool RegularKey(int key, nint focus)
        {
            const int SearchKey = 0x72;
            const int RenameKey = 0x71;
            const int RefreshKey = 0x74;
            switch (key)
            {
                case EnterKey when focus == _address:
                {
                    Submit();
                    break;
                }

                case EnterKey when focus == _edit:
                {
                    OpenSelected();
                    break;
                }

                case EscapeKey:
                {
                    FinishEntry();
                    break;
                }

                case SearchKey:
                {
                    _ = SetFocus(_edit);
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
        /// <param name="message">Original key and focused control.</param>
        /// <returns>Whether consumed.</returns>
        private bool Control(int key, in NativeMessage message)
        {
            const int Shift = 0x10;
            var shift = _host.KeyState(Shift) < 0;
            if (key is >= '1' and <= '9')
            {
                return shift
                    ? ExplorerRows.FromKey(key) is { } rows && ViewShortcut(rows, message.Data)
                    : TabShortcut(key, message.Data);
            }

            var command = ExplorerTabBindings.FromKey(key, shift);
            return command != 0
                ? TabShortcut(command, message.Data)
                : BrowserShortcut(key, message);
        }

        /// <summary>Routes navigation and folder commands separately from list transfers.</summary>
        /// <param name="key">Virtual key pressed with Control.</param>
        /// <param name="message">Original key and focused control.</param>
        /// <returns>Whether consumed.</returns>
        private bool BrowserShortcut(int key, in NativeMessage message)
        {
            if (key is not ('E' or 'F' or 'L' or 'N' or 'R'))
            {
                return message.Window == _list && TransferKey(key, message.Data);
            }

            if (_host.ProtectedChord(key, key == 'N'))
            {
                return false;
            }

            if ((message.Data & FileRepeat) != 0)
            {
                return true;
            }

            InvokeShortcut(key);
            return true;
        }

        /// <summary>Invokes a validated browser shortcut once per press.</summary>
        /// <param name="key">Registered navigation or folder key.</param>
        private void InvokeShortcut(int key)
        {
            switch (key)
            {
                case 'E' or 'F':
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
                    const int Shift = 0x10;
                    Activate(_host.KeyState(Shift) < 0 ? FilePart.New : FilePart.Actions);
                    break;
                }

                default:
                {
                    Activate(FilePart.Refresh);
                    break;
                }
            }
        }

        /// <summary>Handles tab commands once per press while leaving system chords available.</summary>
        /// <param name="command">Tab command or positional digit.</param>
        /// <param name="data">Key state and repeat bits.</param>
        /// <returns>Whether the shortcut was consumed.</returns>
        private bool TabShortcut(int command, nint data)
        {
            if (_host.ProtectedChord(0, true))
            {
                return false;
            }

            if ((data & FileRepeat) == 0)
            {
                RunTabCommand(command);
            }

            return true;
        }

        /// <summary>Executes a tab menu choice or the matching keyboard command.</summary>
        /// <param name="command">Tab command or positional digit.</param>
        private void RunTabCommand(int command)
        {
            if (command == ExplorerTabBindings.Close && _tabs.Count == 1)
            {
                Dispose();
                return;
            }

            var changed = command switch
            {
                ExplorerTabBindings.Close => _tabs.Close(),
                ExplorerTabBindings.New => _tabs.Add(),
                ExplorerTabBindings.Duplicate => _tabs.Duplicate(),
                ExplorerTabBindings.Reopen => _tabs.Reopen(),
                ExplorerTabBindings.Next => _tabs.Select((_tabs.Selected + 1) % _tabs.Count),
                ExplorerTabBindings.Previous => _tabs.Select((_tabs.Selected + _tabs.Count - 1) % _tabs.Count),
                '9' => _tabs.Select(_tabs.Count - 1),
                _ => _tabs.Select(command - '1'),
            };
            if (changed)
            {
                Navigate();
            }
        }

        /// <summary>Handles selection and transfer shortcuts.</summary>
        /// <param name="key">Virtual key.</param>
        /// <param name="data">Native repeat flags.</param>
        /// <returns>Whether consumed.</returns>
        private bool TransferKey(int key, nint data)
        {
            var gesture = FileGestureBindings.FromKey(key);
            if (gesture == FileGesture.None || _host.ProtectedChord(key, AllowsShift(gesture)))
            {
                return false;
            }

            if ((data & FileRepeat) != 0)
            {
                return true;
            }

            const int ShiftKey = 0x10;
            if (gesture == FileGesture.Select)
            {
                _ = SendMessage(_list, SetSelection, _host.KeyState(ShiftKey) < 0 ? 0U : 1U, -1);
                ReadSelection();
                Repaint();
            }
            else
            {
                Activate(gesture switch
                {
                    FileGesture.Invert => FilePart.Invert,
                    FileGesture.Cut => FilePart.Cut,
                    FileGesture.Copy => _host.KeyState(ShiftKey) < 0 ? FilePart.CopyPath : FilePart.Copy,
                    _ => FilePart.Paste,
                });
            }

            return true;
        }

        /// <summary>Restricts single-item commands to an actual, unambiguous selection.</summary>
        private void ReadSelection()
        {
            _status = string.Empty;
            SyncSelection();
        }

        /// <summary>Refreshes the current item and batch label without discarding transfer status.</summary>
        private void SyncSelection()
        {
            var count = SelectionCount;
            _selected = count == 1 ? SingleIndex(_list) : -1;
            _selectionLabel = count > 1 ? $"{count:N0} selected" : string.Empty;
        }

        /// <summary>Captures the current rows before any folder worker can replace their snapshot.</summary>
        /// <param name="move">Whether to stage a move instead of a copy.</param>
        private void StageBatch(bool move)
        {
            var count = SelectionCount;
            if (count > MaximumItems)
            {
                _status = "Select up to 1,024 items or use Windows Explorer.";
                return;
            }

            var paths = CapturePaths(_list, _view, count);
            if (paths.Length != count)
            {
                _status = "The selection changed. Select the items again.";
                return;
            }

            _host.StagePaths(Window, paths, move);
            _status = $"Ready to paste   ·   {count:N0} items";
        }

        /// <summary>Routes native notifications.</summary>
        /// <param name="id">Child ID.</param>
        /// <param name="code">Notification code.</param>
        private void Command(int id, int code)
        {
            switch (id)
            {
                case FolderList when code is 1 or DoubleClick:
                {
                    ReadSelection();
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

                case CancelTransferButton:
                {
                    _host.CancelTransfer();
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
                    Request(true, preserve: true);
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

        /// <summary>Preserves the previous status when the user cancels the picker.</summary>
        /// <param name="part">Requested item command.</param>
        private void ShowItemDialog(FilePart part)
        {
            if (part == FilePart.OpenWith)
            {
                _status = _host.ShowOpenWith(Window, Selected) ?? _status;
                return;
            }

            var count = _pending ? 0 : SelectionCount;
            _status = count > 1
                ? _host.ShowBatchProperties(CapturePaths(_list, _view, count, true))
                : _host.ShowItemProperties(Window, Selected);
        }

        /// <summary>Dispatches view and file actions.</summary>
        /// <param name="part">File action.</param>
        private void Toolbar(FilePart part)
        {
            switch (part)
            {
                case FilePart.FolderTabs or FilePart.FolderWindow:
                {
                    OpenFolders(part);
                    break;
                }

                case FilePart.Actions:
                {
                    _ = _host.OpenExplorer(Directory);
                    break;
                }

                case FilePart.Windows:
                {
                    OpenWindowsExplorer();
                    break;
                }

                case FilePart.CopyPath:
                {
                    CopySelectionPaths();
                    break;
                }

                case FilePart.Invert:
                {
                    if (!_pending)
                    {
                        _host.ChangeFileSelection(_list, _view);
                        ReadSelection();
                        Repaint();
                        _ = SetFocus(_list);
                    }

                    break;
                }

                case FilePart.View:
                {
                    SetView(_rows.Next);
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
                    _host._icons.RefreshImages(_view.Directory);
                    _host.RefreshLocations();
                    Request(true, preserve: true);
                    break;
                }

                default:
                {
                    EditFile(part);
                    break;
                }
            }
        }

        /// <summary>Switches view without consuming protected system combinations.</summary>
        /// <param name="rows">Layout selected with Control and Shift.</param>
        /// <param name="data">Native repeat flags.</param>
        /// <returns>Whether the key was consumed.</returns>
        private bool ViewShortcut(ExplorerRows rows, nint data)
        {
            if (_host.ProtectedChord(0, true))
            {
                return false;
            }

            if ((data & FileRepeat) == 0)
            {
                SetView(rows);
            }

            return true;
        }

        /// <summary>Cycles views for Control wheel input over this file list.</summary>
        /// <param name="message">Native wheel delta and modifier state.</param>
        /// <returns>Whether the gesture belongs to view selection.</returns>
        private bool ViewWheel(in NativeMessage message)
        {
            const int Control = 0x8;
            const int ShiftMask = 0x4;
            const int WheelDelta = 120;
            if (message.Window != _list || (message.Word & (Control | ShiftMask)) != Control || _host.ProtectedChord(0, false))
            {
                _viewWheelRemainder = 0;
                return false;
            }

            _viewWheelRemainder += (short)(message.Word >> 16);
            var steps = _viewWheelRemainder / WheelDelta;
            _viewWheelRemainder %= WheelDelta;
            if (steps != 0)
            {
                CancelDrag();
                var rows = _rows;
                for (var remaining = Math.Abs(steps); remaining > 0; remaining--)
                {
                    rows = steps > 0 ? rows.Next : rows.Previous;
                }

                SetView(rows);
            }

            return true;
        }

        /// <summary>Changes the row presentation without requesting another directory snapshot.</summary>
        /// <param name="rows">Requested presentation.</param>
        private void SetView(ExplorerRows rows)
        {
            _rows = rows;
            _ = SendMessage(_list, ItemHeight, 0, _colors.Scale(rows.Height));
            Arrange();
        }

        /// <summary>Forwards current file rows to Windows, or opens the location directly.</summary>
        private void OpenWindowsExplorer()
        {
            if (_pending || !_host.QueueExplorer(CapturePaths(_list, _view, SelectionCount, true), Directory))
            {
                Launch(Directory.Length == 0 ? ExplorerPath : Directory);
            }
        }

        /// <summary>Copies a complete text selection without changing the shared transfer.</summary>
        private void CopySelectionPaths()
        {
            var paths = _pending ? [] : CapturePaths(_list, _view, SelectionCount, true);
            var error = _host.CopyPaths(Window, paths);
            _status = error.Length == 0 ? "Copied paths to clipboard" : error;
            Repaint();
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
            Request(false, preserve: true);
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

        /// <summary>Routes a single list activation without repeating navigation while Enter is held.</summary>
        /// <param name="data">Native keyboard state.</param>
        /// <returns>Whether the focused list handled the chord.</returns>
        private bool OpenListKey(nint data)
        {
            const int Shift = 0x10;
            const int PreviousState = 1 << 30;
            var control = _host.KeyState(ControlKey) < 0;
            var shift = _host.KeyState(Shift) < 0;
            if (_host.ProtectedChord(0, true) || (control && shift))
            {
                return false;
            }

            if ((data & PreviousState) == 0)
            {
                if (control || shift)
                {
                    Activate(control ? FilePart.FolderTabs : FilePart.FolderWindow);
                }
                else
                {
                    OpenSelected();
                }
            }

            return true;
        }

        /// <summary>Opens a validated folder batch without replacing the current tab.</summary>
        /// <param name="part">New tabs or a separate window.</param>
        private void OpenFolders(FilePart part)
        {
            var folders = _pending ? [] : SelectedFolders(_list, _view);
            if (folders.Length == 0)
            {
                _status = "Select up to eight folders or drives.";
            }
            else if (part == FilePart.FolderWindow)
            {
                _status = _host.OpenFolderWindow(folders);
            }
            else if (_tabs.AddFolders(folders))
            {
                Navigate();
                return;
            }
            else
            {
                _status = "This window supports eight tabs. Open the folders in a new window.";
            }

            Repaint();
        }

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
        /// <param name="focus">Child to select in the destination folder.</param>
        private void Navigate(FolderFocus? focus = null)
        {
            if (Directory.Length == 0)
            {
                _host.RefreshLocations();
            }

            _selected = 0;
            _mode = string.Empty;
            _zipSources = [];
            _status = string.Empty;
            _filter = string.Empty;
            _view.Badges?.Retire();
            _view = new("Opening…");
            _ = SetWindowText(_edit, string.Empty);
            _ = SendMessage(_list, ResetList, 0, 0);
            Arrange();
            Request(true, focus: focus);
            _ = SetFocus(_list);
        }

        /// <summary>Enters a file command using the verified selection.</summary>
        /// <param name="part">File action.</param>
        private void EditFile(FilePart part)
        {
            if (Directory.Length == 0 || _host._operation is not null)
            {
                _status = "Open a folder and wait for any current operation to finish.";
                if (part == FilePart.Copy && BrowserMenuReady && _host.CanCopyIndexed(_view))
                {
                    _status = _host.StageIndexedCopy(Window, _list, _view) ? "Ready to paste" : "Select up to 1,024 items.";
                }

                Repaint();
                return;
            }

            EditReady(part);
        }

        /// <summary>Runs the edit action once the current location permits file operations.</summary>
        /// <param name="part">Target command.</param>
        private void EditReady(FilePart part)
        {
            var row = Selected;
            if (part == FilePart.New)
            {
                Entry("new", "New folder");
            }
            else if (part == FilePart.NewText)
            {
                Entry(NewTextAction, "New text file.txt");
            }
            else if (part == FilePart.Zip)
            {
                EnterArchive();
            }
            else if (part == FilePart.Rename && row.Title is not null)
            {
                _renameSource = row.Target;
                Entry(RenameAction, row.Title);
            }
            else if (part == FilePart.Paste)
            {
                PasteSelection();
            }
            else
            {
                CopySelection(part, row);
            }
        }

        /// <summary>Shift explicitly selects the Windows clipboard even with a staged transfer.</summary>
        private void PasteSelection()
        {
            if (!_host.UseWindowsClipboard())
            {
                _host.StartTransfer(_host._move ? "move" : "copy", _host._transfer, Directory, string.Empty);
                return;
            }

            _status = _acceptsDrops ? _host.ImportFiles(Window, Directory) : "Wait for the folder to finish loading or editing.";
            Repaint();
        }

        /// <summary>Captures the complete visible selection before editing the archive name.</summary>
        private void EnterArchive()
        {
            var count = SelectionCount;
            var paths = CapturePaths(_list, _view, count);
            if (_pending || paths.Length != count)
            {
                _status = "Wait for the folder to load and select up to 1,024 items.";
                Repaint();
                return;
            }

            _zipSources = paths;
            Entry(ZipAction, "Archive.zip");
        }

        /// <summary>Shares the selected source across browser windows and the launcher.</summary>
        /// <param name="part">File operation.</param>
        /// <param name="row">Selected row.</param>
        private void CopySelection(FilePart part, in Tile row)
        {
            var transfer = part is FilePart.Copy or FilePart.Cut;
            if (transfer)
            {
                _host._transfer = [];
            }

            if (transfer && SelectionCount > 1 && !_pending)
            {
                StageBatch(part == FilePart.Cut);
            }
            else if (transfer && row.Target?.Length > 0)
            {
                _host.StagePaths(Window, [row.Target], part == FilePart.Cut);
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

        /// <summary>Opens a virtual destination or browses a detected sync root.</summary>
        /// <param name="part">Sidebar control.</param>
        private void ActivatePlace(FilePart part)
        {
            if (part < FilePart.Cloud1)
            {
                _status = _host.OpenShellPlace(part == FilePart.Network ? NetworkAction : RecycleBinAction);
                Repaint();
                return;
            }

            var index = part - FilePart.Cloud1;
            if (index < _places.Length)
            {
                Visit(_places[index].Target);
            }
        }

        /// <summary>Resolves only known Windows folder names, never shell arguments.</summary>
        /// <param name="value">Address entered by the user.</param>
        /// <returns>Handoff status.</returns>
        private string ShellAddress(string value)
        {
            foreach (var pair in WindowsShortcuts.Folders)
            {
                if (value.Equals(pair.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return _host.OpenShellPlace(pair.Key);
                }
            }

            return "Enter an absolute path or a registered Windows folder name.";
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

                _status = ShellAddress(value);
            }
            else
            {
                _host.StartTransfer(_mode, _mode == ZipAction ? _zipSources : [_renameSource], Directory, value);
            }

            FinishEntry();
        }

        /// <summary>Restores the navigation controls and list focus.</summary>
        private void FinishEntry()
        {
            _mode = string.Empty;
            _zipSources = [];
            ArrangeEntry();
            _ = SetFocus(_list);
            Repaint();
        }
    }
}
