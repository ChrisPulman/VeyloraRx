// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Shelf;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Explorer commands. File IO runs separately from the message pump.</summary>
internal sealed partial class Desktop
{
    /// <summary>Menu commands.</summary>
    private const string FileAction = "file-action";

    /// <summary>Rename a selected file.</summary>
    private const string RenameAction = "rename";

    /// <summary>Current toolbar or text entry operation.</summary>
    private string _fileMode = string.Empty;

    /// <summary>Entry selected when the command menu opened.</summary>
    private Tile _fileSelection;

    /// <summary>Transfer selected by the user inside VeyloraRx.</summary>
    private string _transfer = string.Empty;

    /// <summary>Whether paste should move the original.</summary>
    private bool _move;

    /// <summary>Running operation, independent of navigation.</summary>
    private CancellationTokenSource? _operation;

    /// <summary>Gets the active operation for orderly shutdown and verification.</summary>
    internal Task FileOperation { get; private set; } = Task.CompletedTask;

    /// <summary>Routes the three file toolbar commands.</summary>
    /// <param name="id">Control identifier.</param>
    internal void FileToolbar(int id)
    {
        if (_feed is null)
        {
            return;
        }

        if (id == UpButton)
        {
            Navigate(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_directory)) ?? string.Empty);
            return;
        }

        if (_fileMode.Length == 0)
        {
            _fileSelection = _folderPending ? default : CurrentRow;
        }

        _driveFilter = false;
        _files.Badges?.Retire();
        _fileMode = "menu";
        _files = id == ViewButton ? ViewMenu() : ActionMenu();
        SetText(string.Empty);
        State.Select(0);
        Refresh();
        _ = SetFocus(ListWindow);
    }

    /// <summary>Dispatches menu actions.</summary>
    /// <param name="command">Selected action.</param>
    internal void FileCommand(string command)
    {
        switch (command)
        {
            case "refresh":
            {
                RefreshLocations();
                break;
            }

            case "density":
            {
                _compact = !_compact;
                break;
            }

            case "hidden":
            {
                _hidden = !_hidden;
                break;
            }

            case "windows":
            {
                OpenTarget(_directory.Length == 0 ? ExplorerPath : _directory);
                return;
            }

            case "copy-file" or "cut":
            {
                _transfer = _fileSelection.Target;
                _move = command == "cut";
                break;
            }

            case RenameAction or "new":
            {
                _fileMode = command;
                _files = new("Enter a name", new Tile(command == "new" ? "Create folder" : "Rename selected item", FileAction, command));
                SetText(command == "new" ? string.Empty : _fileSelection.Title);
                _ = SetFocus(Edit);
                Refresh();
                return;
            }

            case "paste":
            {
                BeginFileOperation(_move ? "move" : "copy", string.Empty);
                return;
            }

            case "cancel":
            {
                _operation?.Cancel();
                break;
            }
        }

        Navigate(_directory, command == "refresh");
    }

    /// <summary>Executes file IO and posts completion to the shell.</summary>
    /// <param name="command">Operation.</param>
    /// <param name="source">Original item.</param>
    /// <param name="destination">Destination folder.</param>
    /// <param name="name">New name.</param>
    /// <param name="token">Operation lifetime.</param>
    internal void PerformFileOperation(string command, string source, string destination, string name, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            switch (command)
            {
                case "copy":
                {
                    ExplorerFiles.Copy(source, destination, token);
                    break;
                }

                case "move":
                {
                    ExplorerFiles.Move(source, destination, token);
                    break;
                }

                case RenameAction:
                {
                    ExplorerFiles.Rename(source, name);
                    break;
                }

                default:
                {
                    ExplorerFiles.NewFolder(destination, name);
                    break;
                }
            }

            Enqueue(() => FinishFileOperation(command == "move", null));
        }
        catch (OperationCanceledException)
        {
            Enqueue(() => FinishFileOperation(false, "File operation cancelled."));
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Enqueue(() => FinishFileOperation(false, error.Message));
        }
    }

    /// <summary>Lists selectable ordering and presentation modes.</summary>
    /// <returns>The view menu.</returns>
    private FolderView ViewMenu() => new(
        $"Current order   ·   {_order}",
        new(_compact ? "Show details" : "Compact list", FileAction, "density"),
        new("Name", "sort", nameof(FolderOrder.Name)),
        new("Date modified   ·   newest first", "sort", nameof(FolderOrder.Modified)),
        new("Size   ·   largest first", "sort", nameof(FolderOrder.Size)),
        new("File type", "sort", nameof(FolderOrder.Type)),
        new(_hidden ? "Hide hidden items" : "Show hidden items", FileAction, "hidden"));

    /// <summary>Contextual commands for the selected entry and folder.</summary>
    /// <returns>The actions menu.</returns>
    private FolderView ActionMenu()
    {
        var commands = new List<Tile>();
        if (_operation is not null)
        {
            commands.Add(new("Cancel file operation", FileAction, "cancel"));
        }
        else if (_directory.Length != 0)
        {
            AddOperations(commands);
        }

        commands.Add(new("Connected drives", "browse", string.Empty));
        commands.Add(new("Search connected drives", "prefix", "/"));
        commands.Add(new("Refresh", FileAction, "refresh"));
        commands.Add(new("Open in Windows File Explorer", FileAction, "windows"));
        return new(_fileSelection.Title ?? "File actions", [.. commands]);
    }

    /// <summary>Adds supported file operations.</summary>
    /// <param name="commands">Target menu.</param>
    private void AddOperations(List<Tile> commands)
    {
        if (_transfer.Length != 0)
        {
            commands.Add(new($"Paste here   ·   {Path.GetFileName(_transfer)}", FileAction, "paste"));
        }

        if (_fileSelection.Verb == "file")
        {
            commands.Add(new("Copy file", FileAction, "copy-file"));
        }

        if (_fileSelection.Target?.Length > 0)
        {
            commands.Add(new("Move to another folder", FileAction, "cut"));
            commands.Add(new("Rename", FileAction, RenameAction));
        }

        commands.Add(new("New folder", FileAction, "new"));
    }

    /// <summary>Executes a file page selection or a typed directory path.</summary>
    /// <param name="row">Current selection.</param>
    private void FileChoice(in Tile row)
    {
        if (_fileMode is RenameAction or "new")
        {
            BeginFileOperation(_fileMode, State.Query);
        }
        else if (_fileMode.Length == 0 && Path.IsPathFullyQualified(State.Query))
        {
            Navigate(State.Query);
        }
        else if (_folderPending && _fileMode.Length == 0)
        {
            return;
        }
        else
        {
            ActivateFileRow(row);
        }
    }

    /// <summary>Dispatches a row from the current snapshot or active menu.</summary>
    /// <param name="row">Selected command or directory entry.</param>
    private void ActivateFileRow(in Tile row)
    {
        if (row.Verb == "browse")
        {
            Navigate(row.Target);
        }
        else if (row.Verb == "file")
        {
            OpenTarget(row.Target);
        }
        else if (row.Verb == "sort")
        {
            _order = Enum.Parse<FolderOrder>(row.Target);
            Navigate(_directory);
        }
        else if (row.Verb == "prefix")
        {
            Open(ShellPage.Search);
            SetText(row.Target);
        }
        else if (row.Verb == FileAction)
        {
            FileCommand(row.Target);
        }
    }

    /// <summary>Starts a single cancellable, no-overwrite operation.</summary>
    /// <param name="command">Requested operation.</param>
    /// <param name="name">New name for create and rename.</param>
    private void BeginFileOperation(string command, string name)
    {
        var source = command == RenameAction ? _fileSelection.Target : _transfer;
        var destination = _directory;
        StartTransfer(command, source, destination, name);
        Navigate(destination, false);
    }

    /// <summary>Runs the same no-overwrite transfer for either file surface.</summary>
    /// <param name="command">Operation identifier.</param>
    /// <param name="source">Selected source.</param>
    /// <param name="destination">Target directory.</param>
    /// <param name="name">New leaf name.</param>
    private void StartTransfer(string command, string source, string destination, string name)
    {
        if (_operation is not null)
        {
            _model.AddAlert("A file operation is already in progress. Wait for it to finish and try again.");
            return;
        }

        _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _operation.Token;
        FileOperation = Task.Run(() => PerformFileOperation(command, source, destination, name, token), CancellationToken.None);
    }

    /// <summary>Signals an immediate re-read and communicates failures without blocking the UI.</summary>
    /// <param name="moved">Whether the original path was moved.</param>
    /// <param name="message">Failure reason, if any.</param>
    private void FinishFileOperation(bool moved, string? message)
    {
        _operation?.Dispose();
        _operation = null;
        if (moved)
        {
            _transfer = string.Empty;
        }

        if (message is not null)
        {
            _model.AddAlert(message);
        }

        _feed?.Invalidate();
        foreach (var window in _explorers.Values)
        {
            window.TransferFinished(message);
        }
    }
}
