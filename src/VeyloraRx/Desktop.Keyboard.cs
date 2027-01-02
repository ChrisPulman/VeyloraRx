// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx;

/// <summary>Pairs consumed local keys and leaves system shortcuts with Windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Windows system key press.</summary>
    private const uint SystemKeyDown = 0x104;

    /// <summary>Windows system key release.</summary>
    private const uint SystemKeyUp = 0x105;

    /// <summary>Alt and Shift toggle the Details pane with this key.</summary>
    private const string DetailsPaneKey = "P";

    /// <summary>The standard key release notification.</summary>
    private const uint KeyUp = 0x101;

    /// <summary>Previous state bit for repeated keyboard messages.</summary>
    private const int FileRepeat = 1 << 30;

    /// <summary>Tracks only virtual keys consumed by this desktop's controls.</summary>
    private UInt128 _consumed;

    /// <summary>Routes panel input before dialog translation and pairs handled presses with their releases.</summary>
    /// <param name="message">The current native message.</param>
    /// <param name="passThrough">Whether to bypass dialog translation for a protected combination.</param>
    /// <returns>True for a message consumed by VeyloraRx.</returns>
    internal bool RouteKey(in NativeMessage message, out bool passThrough)
    {
        passThrough = false;
        if (_explorers.Count > 0 && (_explorers.TryGetValue(message.Window, out var explorer) || _explorers.TryGetValue(NativeMethods.GetParent(message.Window), out explorer)))
        {
            passThrough = true;
            return explorer.Key(message);
        }

        if (message.Message is SystemKeyDown or SystemKeyUp && message.Word is EnterKey or PreviousKey)
        {
            passThrough = true;
            return RouteCompactAlt(message);
        }

        return message.Message == MouseWheel ? ScrollResults(in message) : RouteKeyboard(in message, out passThrough);
    }

    /// <summary>Identifies compact file commands with an assigned Shift chord.</summary>
    /// <param name="command">The recognized file shortcut.</param>
    /// <returns>Whether shift belongs to this command.</returns>
    private static bool AllowsShift(FileGesture command) => command is not (FileGesture.None or FileGesture.Cut);

    /// <summary>Resolves an Alt gesture in a focused file surface.</summary>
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

    /// <summary>Leaves Windows and AltGr combinations available on both file surfaces.</summary>
    /// <param name="message">System key press.</param>
    /// <param name="list">File list eligible for Properties.</param>
    /// <returns>Requested file command, or null for a protected chord.</returns>
    private FilePart? FileAltAction(in NativeMessage message, nint list)
    {
        const int Shift = 0x10;
        const int LeftWindows = 0x5B;
        const int RightWindows = 0x5C;
        ReadOnlySpan<int> modifiers = [ControlKey, LeftWindows, RightWindows];
        foreach (var modifier in modifiers)
        {
            if (KeyState(modifier) < 0)
            {
                return null;
            }
        }

        return AltAction((int)message.Word, KeyState(Shift) < 0, message.Window == list);
    }

    /// <summary>Pairs compact Alt shortcuts across panel closure and dispatches once per press.</summary>
    /// <param name="message">System Enter or Up press or release.</param>
    /// <returns>Whether the compact list owns the key.</returns>
    private bool RouteCompactAlt(in NativeMessage message)
    {
        const int Alt = 0x12;
        var bit = (UInt128)1 << (int)message.Word;
        var consumed = (_consumed & bit) != 0;
        if (message.Message == SystemKeyUp)
        {
            _consumed &= ~bit;
            return consumed;
        }

        if ((message.Data & FileRepeat) != 0)
        {
            return consumed;
        }

        _consumed &= ~bit;
        if (!State.IsOpen || message.Window != ListWindow || !CompactMenuReady || KeyState(Alt) >= 0 || FileAltAction(message, ListWindow) is not { } part)
        {
            return false;
        }

        _consumed |= bit;
        DispatchCompactAlt(part);
        return true;
    }

    /// <summary>Uses the same bounded selection, recovery checks and exception handling as the menu.</summary>
    /// <param name="part">Parent folder or Properties.</param>
    private void DispatchCompactAlt(FilePart part)
    {
        if (_trackingFileMenu || CheckFileReveal())
        {
            return;
        }

        if (part == FilePart.Up)
        {
            FileToolbar(UpButton);
        }
        else if (CanInspectSelection(SelectedFileCount(ListWindow)))
        {
            ApplyCompactSelection(_files, (int)FilePart.Properties);
        }
    }

    /// <summary>Pairs key presses and releases while preserving protected shortcuts.</summary>
    /// <param name="message">The native keyboard message.</param>
    /// <param name="passThrough">Whether Windows owns this combination.</param>
    /// <returns>True for a consumed keyboard event.</returns>
    private bool RouteKeyboard(in NativeMessage message, out bool passThrough)
    {
        passThrough = false;
        if (message.Message is not (KeyDown or KeyUp) || message.Word > 0x7F)
        {
            return false;
        }

        var key = (int)message.Word;
        var bit = (UInt128)1 << key;
        var consumed = (_consumed & bit) != 0;
        _consumed &= ~bit;
        if (message.Message == KeyUp)
        {
            return consumed;
        }

        if (!State.IsOpen || (message.Window != Edit && message.Window != ListWindow))
        {
            return false;
        }

        var compact = CompactShortcut(message.Window, key);
        passThrough = ProtectedChord(key, AllowsShift(compact));
        if (passThrough || !DispatchPanelKey(compact, message))
        {
            return false;
        }

        _consumed |= bit;
        return true;
    }

    /// <summary>Leaves native editing and launcher shortcuts untouched outside folder lists.</summary>
    /// <param name="window">Input target.</param>
    /// <param name="key">Virtual key.</param>
    /// <returns>A supported file shortcut or zero.</returns>
    private FileGesture CompactShortcut(nint window, int key) =>
        State.Page != ShellPage.Files || window != ListWindow || _fileMode.Length != 0 ? FileGesture.None : FileShortcut(key);

    /// <summary>Chooses a file command after confirming native list focus.</summary>
    /// <param name="key">The pressed virtual key.</param>
    /// <returns>The recognized shortcut or zero.</returns>
    private FileGesture FileShortcut(int key)
    {
        const int Shift = 0x10;
        if (KeyState(ControlKey) >= 0)
        {
            return key == EnterKey && KeyState(Shift) < 0 ? FileGesture.OpenWindow : FileGesture.None;
        }

        return key == 'N' && KeyState(Shift) < 0 ? FileGesture.NewFolder : FileGestureBindings.FromKey(key);
    }

    /// <summary>Handles the shared transfer selection on the window thread.</summary>
    /// <param name="key">Compact file shortcut or zero for ordinary input.</param>
    /// <param name="message">Original window message.</param>
    /// <returns>Whether this shortcut was consumed.</returns>
    private bool DispatchPanelKey(FileGesture key, in NativeMessage message)
    {
        const int Shift = 0x10;
        if (key == FileGesture.None)
        {
            return HandleKey(message);
        }

        if ((message.Data & FileRepeat) != 0)
        {
            return true;
        }

        if (key == FileGesture.OpenWindow)
        {
            CompleteHandoff(OpenFolderWindow(CompactFolders()));
        }
        else if (key == FileGesture.NewFolder)
        {
            NewCompactFolder();
        }
        else if (key == FileGesture.Select)
        {
            SetCompactSelection(KeyState(Shift) >= 0);
        }
        else if (key == FileGesture.Invert)
        {
            FileToolbar(InvertButton);
        }
        else if (key == FileGesture.Paste)
        {
            PasteCompactSelection();
        }
        else
        {
            StageCompactTransfer(key);
        }

        return true;
    }

    /// <summary>Starts a folder name only for an idle, loaded directory.</summary>
    private void NewCompactFolder()
    {
        if (!_folderPending && _files.Directory.Length > 0 && _operation is null)
        {
            FileCommand("new");
        }
    }

    /// <summary>Checks the common paste source for files and shortcuts on either surface.</summary>
    /// <returns>Whether the Windows clipboard takes priority over the staged selection.</returns>
    private bool UseWindowsClipboard()
    {
        const int Shift = 0x10;
        return _transfer.Length == 0 || KeyState(Shift) < 0;
    }

    /// <summary>Prefers staged transfers unless Shift requests an external copy.</summary>
    private void PasteCompactSelection()
    {
        if (!_folderPending && _files.Directory.Length > 0)
        {
            FileCommand(UseWindowsClipboard() ? WindowsPaste : "paste");
        }
    }

    /// <summary>Checks indexed copy readiness.</summary>
    /// <returns>Whether the indexed selection is current and idle.</returns>
    private bool ReadyForIndexedCopy() => !_folderPending && CanCopyIndexed(_files);

    /// <summary>Stages the active folder selection without reopening or reloading the folder.</summary>
    /// <param name="key">Selected copy or move key.</param>
    private void StageCompactTransfer(FileGesture key)
    {
        const int Shift = 0x10;
        var text = KeyState(Shift) < 0;
        if (_files.IsIndexed && !text)
        {
            if (key == FileGesture.Copy && ReadyForIndexedCopy())
            {
                _ = StageIndexedCopy(Panel, ListWindow, _files);
            }

            return;
        }

        CaptureCompactSelection(text);
        if (text)
        {
            var error = CopyCompactPaths();
            if (error.Length > 0)
            {
                CompleteHandoff(error);
            }

            return;
        }

        var paths = _menuPaths;
        _menuPaths = [];
        if (_fileSelection.Target?.Length > 0 && _files.Directory.Length > 0)
        {
            paths = [_fileSelection.Target];
        }

        StagePaths(Panel, paths, key == FileGesture.Cut);
    }

    /// <summary>Preserves shell modifiers, text selection, and system editing combinations.</summary>
    /// <param name="key">Current virtual key.</param>
    /// <param name="select">Whether Shift clears a file selection.</param>
    /// <returns>True for an unassigned modifier combination.</returns>
    private bool ProtectedChord(int key, bool select)
    {
        const int Shift = 0x10;
        const int Alt = 0x12;
        const int LeftWindows = 0x5B;
        const int RightWindows = 0x5C;
        return KeyState(LeftWindows) < 0 || KeyState(RightWindows) < 0 || KeyState(Alt) < 0 || (KeyState(Shift) < 0 && !select)
            || (KeyState(ControlKey) < 0 && key is EnterKey or EscapeKey or DeleteKey);
    }
}
