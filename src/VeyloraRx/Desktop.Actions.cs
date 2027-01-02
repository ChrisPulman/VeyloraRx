// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Globalization;
using VeyloraRx.Clipboard;
using VeyloraRx.Controls;
using VeyloraRx.Core;
using VeyloraRx.Plans;
using VeyloraRx.Settings;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Routes native input to shell actions on the message thread.</summary>
internal sealed partial class Desktop
{
    /// <summary>Defines the enter key.</summary>
    private const int EnterKey = 13;

    /// <summary>Defines the escape key.</summary>
    private const int EscapeKey = 27;

    /// <summary>Defines the previous key.</summary>
    private const int PreviousKey = 38;

    /// <summary>Defines the next key.</summary>
    private const int NextKey = 40;

    /// <summary>Defines the delete key.</summary>
    private const int DeleteKey = 46;

    /// <summary>Defines the left key.</summary>
    private const int LeftKey = 37;

    /// <summary>Defines the right key.</summary>
    private const int RightKey = 39;

    /// <summary>Defines the control key.</summary>
    private const int ControlKey = 17;

    /// <summary>Defines the key down.</summary>
    private const int KeyDown = 0x100;

    /// <summary>Defines the edit changed.</summary>
    private const int EditChanged = 0x300;

    /// <summary>Defines the double click.</summary>
    private const int DoubleClick = 2;

    /// <summary>Defines the selection.</summary>
    private const uint Selection = 0x188;

    /// <summary>Defines the set caret.</summary>
    private const uint SetCaret = 0xB1;

    /// <summary>Defines the set redraw.</summary>
    private const uint SetRedraw = 0xB;

    /// <summary>Defines the launch verb.</summary>
    private const string LaunchVerb = "launch";

    /// <summary>Defines the window verb.</summary>
    private const string WindowVerb = "window";

    /// <summary>Defines the task verb.</summary>
    private const string TaskVerb = "task";

    /// <summary>Defines the shelf verb.</summary>
    private const string ShelfVerb = "shelf";

    /// <summary>Gets the user-authorized clipboard reader.</summary>
    internal Func<nint, bool> ReadClipboard { get; init; }

    /// <summary>Gets the clipboard writer for explicitly selected results.</summary>
    internal Func<nint, string, bool> WriteClipboard { get; init; } = ClipboardText.WriteText;

    /// <summary>Gets the file reference reader for explicit Windows paste requests.</summary>
    internal Func<nint, string[]> ReadFileClipboard { get; init; } = ClipboardText.ReadFiles;

    /// <summary>Gets the file reference writer for explicit Copy commands.</summary>
    internal Func<nint, ReadOnlySpan<string>, bool> WriteFileClipboard { get; init; } = ClipboardText.WriteFiles;

    /// <summary>Gets the handler for allowlisted Windows controls.</summary>
    internal Action<string> ExecuteControl { get; init; } = SystemControls.Execute;

    /// <summary>Gets the Windows key-state reader.</summary>
    internal Func<int, short> KeyState { get; init; } = GetKeyState;

    /// <summary>Gets the shell file activation handler.</summary>
    internal Func<nint, string, int> LaunchFile { get; init; } = ShellLaunch.Open;

    /// <summary>Gets the current row.</summary>
    private Tile CurrentRow => _compactCount == 1 && State.SelectedIndex < ResultCount ? ResultAt(State.SelectedIndex) : default;

    /// <summary>Constructs a candidate from the current settings snapshot.</summary>
    /// <param name="row">The selected setting.</param>
    /// <param name="settings">The active snapshot.</param>
    /// <returns>The requested change, or null for an unknown action.</returns>
    private static UserSettings? UpdatePreference(in Tile row, UserSettings settings) => row.Verb switch
    {
        "layout" => settings with { Layout = row.Target },
        "screens" => settings with { Displays = row.Target },
        "takeover" => settings with { Takeover = !settings.Takeover },
        ShellModel.CacheVerb => settings with { PersistDriveCache = !settings.PersistDriveCache },
        "history" => settings with { ClipboardHistory = !settings.ClipboardHistory },
        "clock" => settings with { ShowClock = !settings.ShowClock },
        "reserve" => settings with { DockReserve = !settings.DockReserve },
        "autohide" => settings with { DockAutoHide = !settings.DockAutoHide },
        "windows-alignment" => settings with { WindowsLeftAligned = !settings.WindowsLeftAligned },
        "windows-search" => settings with { WindowsSearch = settings.WindowsSearch switch { "Box" => "Label", "Label" => "Icon", "Icon" => "Hidden", _ => "Box" } },
        "edge" => settings with { DockEdge = settings.DockEdge == "top" ? "bottom" : "top", BarEdge = settings.DockEdge },
        "theme" => settings with { Theme = row.Target },
        _ => null,
    };

    /// <summary>Shows a page and gives its input control keyboard focus.</summary>
    /// <param name="page">The page.</param>
    private void Open(ShellPage page)
    {
        _removal = null;
        _model.ApplicationFilter = null;
        State.Open(page);
        SetText(string.Empty);
        _ = SetForegroundWindow(Panel);
        _ = SetFocus(Edit);
    }

    /// <summary>Updates the native panel when navigation changes.</summary>
    /// <param name="page">The page.</param>
    private void PageChanged(ShellPage page)
    {
        _wheelRemainder = 0;
        _removal = null;
        FilePage(page);
        OutputPage(page);
        if (page != ShellPage.Snap)
        {
            _model.SnapTarget = null;
        }

        if (page == ShellPage.Closed)
        {
            StopPanelMotion();
            HidePreview();
            _ = ShowWindow(Panel, Hide);
            return;
        }

        _ = SetWindowText(Panel, $"VeyloraRx  /  {page}");
        ArrangeViewClose();
        _ = SendText(Edit, 0x1501, 1, page == ShellPage.Search ? "Search apps, files and commands" : $"Filter {page}");
        Refresh();
        ShowPanel(IsWindowVisible(Panel) == 0 && MotionAllowed());
    }

    /// <summary>Replaces the search input and moves the caret to its end.</summary>
    /// <param name="query">The query.</param>
    private void SetText(string query)
    {
        _ = SetWindowText(Edit, query);
        _ = SendMessage(Edit, SetCaret, (nuint)query.Length, query.Length);
    }

    /// <summary>Updates list contents without repainting intermediate rows.</summary>
    private void Refresh()
    {
        if (!State.IsOpen)
        {
            return;
        }

        _ = SendMessage(ListWindow, SetRedraw, 0, 0);
        _ = SendMessage(ListWindow, ResetList, 0, 0);
        if (State.Page == ShellPage.Files)
        {
            FillFiles();
        }
        else
        {
            _model.Project();
            foreach (var row in _model.Rows)
            {
                _ = SendText(ListWindow, AddString, 0, row.Title);
            }
        }

        State.Select(Math.Max(0, Math.Min(State.SelectedIndex, ResultCount - 1)));
        SelectRow(State.SelectedIndex);
        _ = SendMessage(ListWindow, SetRedraw, 1, 0);
        _ = InvalidateRect(ListWindow, 0, 1);
        ArrangeGallery();
        ArrangePaging();
    }

    /// <summary>Mirrors the active row into the native list.</summary>
    /// <param name="index">The index.</param>
    private void SelectRow(int index)
    {
        if (_removal is { } pending && !StillSelected(pending))
        {
            _removal = null;
        }

        if (_gallery)
        {
            for (var id = FirstStyle; id < StyleEnd; id++)
            {
                _ = InvalidateRect(GetDlgItem(Panel, id), 0, 0);
            }
        }

        _compactCount = 1;
        if (State.Page == ShellPage.Files)
        {
            SelectFileRow(ListWindow, index);
        }
        else
        {
            _ = SendMessage(ListWindow, SelectListItem, (nuint)index, 0);
        }

        UpdateSelectionActions();
    }

    /// <summary>Updates commands without collapsing an extended native selection.</summary>
    private void UpdateSelectionActions()
    {
        UpdatePinActions();
        UpdatePreview();
        var action = GetDlgItem(Panel, ActionButton);
        Caption(GetDlgItem(Panel, DisplayButton), CurrentRow.Verb == WindowVerb ? "Snap" : "Layout");
        Caption(action, _compactCount > 1 ? $"{_compactCount:N0} selected" : TileText.Action(PreviewRow));
        _ = EnableWindow(action, CurrentRow.Title is null ? 0 : 1);
        _ = InvalidateRect(Panel, 0, 0);
    }

    /// <summary>Copies the bounded native edit text into reactive state.</summary>
    private unsafe void ReadQuery()
    {
        char* buffer = stackalloc char[InputLength + 1];
        var length = GetWindowText(Edit, buffer, InputLength + 1);
        _removal = null;
        State.SetQuery(new(buffer, 0, length));
    }

    /// <summary>Reflects the current native selection.</summary>
    /// <param name="code">List notification.</param>
    private void ListActivated(int code)
    {
        if (State.Page == ShellPage.Files)
        {
            ReadCompactSelection();
        }
        else
        {
            State.Select((int)SendMessage(ListWindow, Selection, 0, 0));
        }

        if (code == DoubleClick)
        {
            InvokeCurrent();
        }
    }

    /// <summary>Routes a control notification by its identifier.</summary>
    /// <param name="window">Source surface.</param>
    /// <param name="id">The id.</param>
    /// <param name="code">The code.</param>
    private void Command(nint window, int id, int code)
    {
        var strip = StripFor(window);
        if (strip is not null)
        {
            ActivateScreen(strip.Monitor.Handle);
        }

        switch (id)
        {
            case EditId when code == EditChanged:
            {
                ReadQuery();
                break;
            }

            case ListId or FolderList when code is 1 or DoubleClick:
            {
                ListActivated(code);
                break;
            }

            case ExplorerButton or FileWindowButton:
            {
                ExpandFiles();
                break;
            }

            case >= UpButton and <= InvertButton:
            {
                FileToolbar(id);
                break;
            }

            case PinEarlierButton or PinLaterButton:
            {
                MovePin(id);
                break;
            }

            case >= FirstStyle and < StyleEnd:
            {
                ChooseStyle(id);
                break;
            }

            case >= FirstTask:
            {
                ToggleTask(strip, id - FirstTask);
                break;
            }

            case > 0 and <= (int)ShellPage.Performance:
            {
                Open((ShellPage)id);
                break;
            }

            default:
            {
                SurfaceAction(id);
                break;
            }
        }
    }

    /// <summary>Routes keyboard input while a panel owns focus.</summary>
    /// <param name="message">The message.</param>
    /// <returns>Whether the operation succeeded.</returns>
    private bool HandleKey(in NativeMessage message)
    {
        if (IsRepeatedAction(in message) || MovePinnedItem((int)message.Word))
        {
            return true;
        }

        if (_gallery && MoveStyle((int)message.Word))
        {
            return true;
        }

        switch ((int)message.Word)
        {
            case EnterKey:
            {
                InvokeCurrent();
                break;
            }

            case EscapeKey:
            {
                Back();
                break;
            }

            case PageUpKey or PageDownKey when !_gallery:
            {
                ChangePage(message.Word == PageUpKey);
                break;
            }

            case PreviousKey when KeyState(ControlKey) < 0:
            {
                return Snap(CurrentRow, PreviousKey);
            }

            case PreviousKey:
            {
                State.Move(-1, ResultCount);
                break;
            }

            case NextKey:
            {
                State.Move(1, ResultCount);
                break;
            }

            default:
            {
                return Shortcuts((int)message.Word);
            }
        }

        return true;
    }

    /// <summary>Applies keyboard actions to the selected row.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether the operation succeeded.</returns>
    private bool Shortcuts(int key)
    {
        var row = CurrentRow;
        if (key == DeleteKey && GetFocus() == ListWindow)
        {
            RequestRemoval(row);
            return true;
        }

        if (KeyState(ControlKey) >= 0)
        {
            return false;
        }

        return ControlShortcut(key, row);
    }

    /// <summary>Routes Control shortcuts for launcher results.</summary>
    /// <param name="key">Virtual key.</param>
    /// <param name="row">Current selection.</param>
    /// <returns>Whether handled.</returns>
    private bool ControlShortcut(int key, in Tile row)
    {
        if (key == ShortcutGuide.Browser && State.Page == ShellPage.Files)
        {
            ExpandFiles();
            return true;
        }

        if (key == ShortcutGuide.Pin && row.Verb == LaunchVerb)
        {
            EditSelection(row, true);
            return true;
        }

        if (key == ShortcutGuide.Group && row.Verb == WindowVerb && FindTask(row.Target) is { } task)
        {
            OpenGroup(task);
            return true;
        }

        return key == ShortcutGuide.Snap ? OpenSnap(row) : Snap(row, key);
    }

    /// <summary>Positions the selected window on its current monitor.</summary>
    /// <param name="row">The row.</param>
    /// <param name="key">The key.</param>
    /// <returns>Whether the operation succeeded.</returns>
    private bool Snap(in Tile row, int key)
    {
        if (row.Verb != WindowVerb || key is not (LeftKey or RightKey or PreviousKey))
        {
            return false;
        }

        var position = key switch
        {
            LeftKey => SnapPosition.Left,
            RightKey => SnapPosition.Right,
            _ => SnapPosition.Maximize,
        };
        return FindTask(row.Target) is { } target && _tasks.Snap(target, position);
    }

    /// <summary>Removes the selected item or sends a close request to its window.</summary>
    /// <param name="row">The row.</param>
    private void Remove(in Tile row)
    {
        switch (row.Verb)
        {
            case TaskVerb:
            {
                _model.Plans.Delete(Guid.Parse(row.Target));
                break;
            }

            case WindowVerb when row.Window is { } task && FindTask(row.Target) == task:
            {
                _ = _tasks.Close(task);
                break;
            }

            case ShelfVerb:
            {
                _ = _model.Shelf.Remove(row.Target);
                break;
            }

            case LaunchVerb when State.Page == ShellPage.Pins:
            {
                _model.TogglePin(row.Target);
                UpdateDock();
                break;
            }
        }

        Refresh();
    }

    /// <summary>Resolves a stored handle against the latest window snapshot.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The resulting find task value.</returns>
    private WindowItem? FindTask(string target)
    {
        var handle = long.Parse(target, CultureInfo.InvariantCulture);
        foreach (var task in _model.Windows)
        {
            if (task.Handle == handle)
            {
                return task;
            }
        }

        return null;
    }

    /// <summary>Runs the highlighted action and reports operation failures in Alerts.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void InvokeCurrent() => AcceptSelection(Environment.TickCount64);

    /// <summary>Opens the switcher for a dock group or the selected application.</summary>
    /// <param name="task">The window identifying the requested application.</param>
    private void OpenGroup(WindowItem task)
    {
        Open(ShellPage.Windows);
        _model.ApplicationFilter = task;
        Refresh();
    }

    /// <summary>Reports both dock and launcher errors without leaving the shell.</summary>
    /// <param name="row">The selected action.</param>
    private void InvokeSafely(in Tile row)
    {
        try
        {
            if (State.Page == ShellPage.Files)
            {
                FileChoice(row);
            }
            else
            {
                InvokeRow(row);
            }
        }
        catch (SettingsConflictException)
        {
            ShowConflict();
        }
        catch (Exception error) when (error is System.Text.Json.JsonException or Win32Exception or IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            _model.AddAlert(error.Message);
            if (!_revealed)
            {
                Open(ShellPage.Notifications);
            }
        }
    }

    /// <summary>Applies a one-time layout to the launcher monitor or restores the last placement snapshot.</summary>
    /// <param name="row">An arrangement name or the undo command.</param>
    private void ArrangeWorkspace(in Tile row)
    {
        _arrangements ??= new();
        if (row.Verb == ShellModel.SnapVerb)
        {
            PlaceWindow(_arrangements, row);
            return;
        }

        var target = row.Target;
        var changed = target == "Undo" ? _arrangements.Undo() : _arrangements.Arrange(Enum.Parse<WindowLayoutKind>(target), Panel);
        if (changed > 0)
        {
            State.Close();
            return;
        }

        _model.AddAlert("No eligible windows were found for this arrangement.");
        Open(ShellPage.Notifications);
    }

    /// <summary>Routes the selected shell command.</summary>
    /// <param name="row">The row.</param>
    private void InvokeRow(in Tile row)
    {
        switch (row.Verb)
        {
            case ShellModel.MoreFiles:
            {
                MoreFileResults();
                break;
            }

            case "workspace":
            {
                Workspace(row.Target);
                break;
            }

            case "open":
            {
                Open(Enum.Parse<ShellPage>(row.Target));
                break;
            }

            case "prefix" or ShellModel.EditPlanVerb or ShellModel.ZoneVerb:
            {
                EditInput(row);
                break;
            }

            case "reveal":
            {
                Reveal();
                break;
            }

            case "quit":
            {
                QuitDesktop();
                break;
            }

            case "plan":
            {
                CreatePlan(row.Target);
                break;
            }

            case TaskVerb:
            {
                ChangeTask(Guid.Parse(row.Target));
                Refresh();
                break;
            }

            case "dismiss":
            {
                _model.Alerts.RemoveAt(int.Parse(row.Target, CultureInfo.InvariantCulture));
                Refresh();
                break;
            }

            default:
            {
                RunAction(row);
                break;
            }
        }
    }

    /// <summary>Opens the browser associated with the chosen command.</summary>
    /// <param name="verb">A guide link or the native Explorer handoff.</param>
    private void OpenBrowser(string verb)
    {
        if (verb == ShortcutGuide.BrowserVerb)
        {
            ExpandFiles();
        }
        else
        {
            Launch(ExplorerPath);
        }
    }

    /// <summary>Executes a user-selected launcher action.</summary>
    /// <param name="row">The row.</param>
    private void RunAction(in Tile row)
    {
        if (row.Verb is ShellModel.ArrangeVerb or ShellModel.SnapVerb)
        {
            ArrangeWorkspace(row);
            return;
        }

        switch (row.Verb)
        {
            case "copy":
            {
                CopySelection(row.Target);
                break;
            }

            case ShortcutGuide.BrowserVerb or "explorer":
            {
                OpenBrowser(row.Verb);
                break;
            }

            case LaunchVerb or ShelfVerb:
            {
                LaunchSelection(row);
                break;
            }

            case ShellModel.NativeVerb:
            {
                Reveal();
                ExecuteControl(row.Target);
                break;
            }

            case OutputReading.Verb:
            {
                AdjustOutput(row.Target);
                break;
            }

            case "control":
            {
                State.Close();
                ExecuteControl(row.Target);
                break;
            }

            case WindowVerb when FindTask(row.Target) is { } task:
            {
                State.Close();
                _ = _tasks.Activate(task);
                break;
            }

            case "desktop":
            {
                State.Close();
                _ = _tasks.ShowDesktop();
                break;
            }

            default:
            {
                Preference(row, true);
                break;
            }
        }
    }

    /// <summary>Closes the panel after a successful copy.</summary>
    /// <param name="target">Selected text.</param>
    private void CopySelection(string target)
    {
        if (WriteClipboard(Bar, target))
        {
            State.Close();
        }
    }

    /// <summary>Only launcher results may use a validated AppsFolder identity.</summary>
    /// <param name="row">Selected application or shelf item.</param>
    private void LaunchSelection(in Tile row)
    {
        if (row.Verb == LaunchVerb && PackageCatalog.IsTarget(row.Target))
        {
            OpenTarget(row.Target);
        }
        else if (Path.IsPathFullyQualified(row.Target))
        {
            Launch(row.Target);
        }
    }

    /// <summary>Opens an existing absolute file or folder selected by the user.</summary>
    /// <param name="path">The path.</param>
    /// <exception cref="FileNotFoundException">The selected item no longer exists.</exception>
    /// <exception cref="Win32Exception">The shell could not open the selected target.</exception>
    private void Launch(string path)
    {
        var resolved = Path.GetFullPath(path);
        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            throw new FileNotFoundException("The selected target is missing.", resolved);
        }

        OpenTarget(resolved);
    }

    /// <summary>Hands a validated packaged identity or local target to Windows.</summary>
    /// <param name="resolved">Resolved target.</param>
    /// <exception cref="Win32Exception">Windows declined to open the item.</exception>
    private void OpenTarget(string resolved)
    {
        State.Close();
        if (LaunchFile(Bar, resolved) == 0)
        {
            throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Keeps calendar and appointment choices on the current page.</summary>
    /// <param name="row">The selected edit action.</param>
    private void EditInput(in Tile row)
    {
        if (row.Verb == "prefix")
        {
            Open(ShellPage.Search);
        }

        SetText(ShellModel.PlanInput(State.Query, row));
        _ = SetFocus(Edit);
    }

    /// <summary>Shows the new plan or explains why the schedule was rejected.</summary>
    /// <param name="command">The selected launcher command.</param>
    private void CreatePlan(string command)
    {
        if (_model.Plans.Execute(command))
        {
            Open(ShellPage.Plans);
            Refresh();
        }
        else
        {
            _model.AddAlert("Plan not saved. Check the date, time, Windows time zone or timer duration. A clock change can skip a time.");
            Open(ShellPage.Notifications);
        }
    }

    /// <summary>Completes a task or changes the state of a countdown.</summary>
    /// <param name="id">The id.</param>
    private void ChangeTask(Guid id)
    {
        var book = _model.Plans;
        foreach (var entry in book.Rows)
        {
            if (entry.Id != id)
            {
                continue;
            }

            if (entry.Kind != PlanKind.Timer)
            {
                book.Complete(id);
            }
            else if (entry.IsCompleted)
            {
                book.Restart(id);
            }
            else if (entry.IsPaused)
            {
                book.Resume(id);
            }
            else
            {
                book.Pause(id);
            }

            return;
        }
    }

    /// <summary>Persists the selected option and refreshes shell surfaces.</summary>
    /// <param name="row">The row.</param>
    /// <param name="interactive">Whether this was a local user action.</param>
    private void Preference(in Tile row, bool interactive = false)
    {
        if (row.Verb == ShellModel.RebuildVerb)
        {
            RebuildDriveCache();
            return;
        }

        if (row.Verb == "rescan")
        {
            RequestRepair();
            Open(ShellPage.Search);
            return;
        }

        if (row.Verb == ShellModel.ConflictVerb)
        {
            _model.ResolveConflict(row.Target);
        }
        else if (row.Verb == "reload")
        {
            _model.Reload();
        }
        else if (UpdatePreference(row, _model.Settings) is { } updated)
        {
            _model.Save(updated, interactive);
        }
        else
        {
            return;
        }

        ApplyCachePreference();
        Reposition();
        Refresh();
    }

    /// <summary>Reads eligible clipboard text only while history is enabled.</summary>
    private void Capture()
    {
        if (_revealed || !_model.Settings.ClipboardHistory)
        {
            return;
        }

        _ = ReadClipboard(Bar);
        if (State.Page == ShellPage.Clipboard)
        {
            Refresh();
        }
    }

    /// <summary>Adds dropped paths to the file shelf and releases the native payload.</summary>
    /// <param name="drop">The drop.</param>
    private unsafe void Drop(nint drop)
    {
        const int PathCapacity = 4096;
        const uint MaxFiles = 32;
        try
        {
            var count = Math.Min(MaxFiles, DragQueryFile(drop, uint.MaxValue, null, 0));
            var paths = new string[count];
            var accepted = 0;
            char* buffer = stackalloc char[PathCapacity];
            for (uint index = 0; index < count; index++)
            {
                var length = DragQueryFile(drop, index, buffer, PathCapacity);
                if (length is 0 or >= PathCapacity - 1)
                {
                    continue;
                }

                paths[accepted] = new(buffer, 0, (int)length);
                accepted++;
            }

            _ = _model.Shelf.AddRange(paths.AsSpan(0, accepted));
            Open(ShellPage.Shelf);
            Refresh();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _model.AddAlert(error.Message);
            Open(ShellPage.Notifications);
        }
        finally
        {
            DragFinish(drop);
        }
    }
}
