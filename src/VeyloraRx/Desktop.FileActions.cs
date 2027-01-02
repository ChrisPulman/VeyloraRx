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
    /// <summary>Registered network browser.</summary>
    internal const string NetworkAction = "network-folder";

    /// <summary>Registered Recycle Bin.</summary>
    internal const string RecycleBinAction = "recycle-bin";

    /// <summary>Folder or drive row.</summary>
    internal const string BrowseItem = "browse";

    /// <summary>Stages a file selection for copying.</summary>
    private const string CopyFileAction = "copy-file";

    /// <summary>Menu commands.</summary>
    private const string FileAction = "file-action";

    /// <summary>Regular file row.</summary>
    private const string FileItem = "file";

    /// <summary>Copy selected filesystem paths as text.</summary>
    private const string CopyPathAction = "copy-path";

    /// <summary>Copy the Windows clipboard selection independently of local transfers.</summary>
    private const string WindowsPaste = "paste-windows";

    /// <summary>Choose an app for a file.</summary>
    private const string OpenWithAction = "open-with";

    /// <summary>Create a text document.</summary>
    private const string NewTextAction = "new-text";

    /// <summary>Creates a staged blank bitmap.</summary>
    private const string NewBitmapAction = "new-bitmap";

    /// <summary>Create a ZIP archive from the current selection.</summary>
    private const string ZipAction = "zip";

    /// <summary>Create a sibling shell link on the transfer worker.</summary>
    private const string ShortcutAction = "shortcut";

    /// <summary>Rename a selected file.</summary>
    private const string RenameAction = "rename";

    /// <summary>Only this fixed context-menu verb may be requested by the Properties command.</summary>
    private const string PropertiesAction = "properties";

    /// <summary>Opens the captured folder selection in a separate file window.</summary>
    private const string FolderWindowAction = "folder-window";

    /// <summary>Current toolbar or text entry operation.</summary>
    private string _fileMode = string.Empty;

    /// <summary>Entry selected when the command menu opened.</summary>
    private Tile _fileSelection;

    /// <summary>Transfer selected by the user inside VeyloraRx.</summary>
    private string[] _transfer = [];

    /// <summary>Whether paste should move the original.</summary>
    private bool _move;

    /// <summary>Folder awaiting confirmation of a local rename before reconciling watcher rows.</summary>
    private string? _renamingFolder;

    /// <summary>Running operation, independent of navigation.</summary>
    private CancellationTokenSource? _operation;

    /// <summary>Gets the active operation for orderly shutdown and verification.</summary>
    internal Task FileOperation { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the worker-side copy boundary.</summary>
    internal Action<string, string, TransferMeter> CopyItem { get; init; } = ExplorerFiles.CopyTracked;

    /// <summary>Gets the outstanding background Explorer selection.</summary>
    internal Task ExplorerHandoff { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the shell selection function invoked on a COM worker.</summary>
    internal Func<nint, uint, nint, uint, int> SelectInExplorer { get; init; } = Windows.NativeMethods.SHOpenFolderAndSelectItems;

    /// <summary>Gets the native merged property sheet for a batch.</summary>
    internal Func<nint, uint, int> PresentProperties { get; init; } = Windows.NativeMethods.SHMultiFileProperties;

    /// <summary>Gets the Windows Properties handoff for both browser surfaces.</summary>
    internal Func<nint, string, int> LaunchProperties { get; init; } = ShellLaunch.Properties;

    /// <summary>Gets the synchronous Windows application picker.</summary>
    internal Func<nint, nint, int> ChooseApplication { get; init; } = NativeMethods.OpenWithDialog;

    /// <summary>Accepts only concrete filesystem results, never an action, status or partial address.</summary>
    /// <param name="row">Selection from the virtual list.</param>
    /// <returns>Whether the item has an absolute path.</returns>
    internal static bool CanShowProperties(in Tile row) =>
        row.Verb is BrowseItem or FileItem && Path.IsPathFullyQualified(row.Target) && !row.Target.Contains('\0');

    /// <summary>Offers a single file to the system chooser on the owning UI thread.</summary>
    /// <param name="owner">Invoking window.</param>
    /// <param name="row">Selected filesystem item.</param>
    /// <returns>Null on cancellation, empty on success, otherwise an error message.</returns>
    internal string? ShowOpenWith(nint owner, in Tile row)
    {
        const int Cancelled = unchecked((int)0x800704C7);
        if (row.Verb != FileItem || !CanShowProperties(row))
        {
            return "Select one file to choose an app.";
        }

        var result = ShellLaunch.OpenWith(owner, row.Target, ChooseApplication);
        return result switch
        {
            0 => string.Empty,
            Cancelled => null,
            _ => $"Windows could not open the app chooser (0x{result:X8}).",
        };
    }

    /// <summary>Routes the compact file toolbar commands.</summary>
    /// <param name="id">Control identifier.</param>
    internal void FileToolbar(int id)
    {
        if (_feed is null)
        {
            return;
        }

        if (id == InvertButton)
        {
            if (_fileMode.Length == 0 && !_folderPending)
            {
                ChangeFileSelection(ListWindow, _files);
                ReadCompactSelection();
                _ = SetFocus(ListWindow);
            }

            return;
        }

        if (id == UpButton)
        {
            Navigate(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_directory)) ?? string.Empty);
            return;
        }

        if (_fileMode.Length == 0)
        {
            RememberFolder();
            CaptureCompactSelection(true);
            _menuFolders = CompactFolders();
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
                _icons.RefreshImages(_directory);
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

            case var _ when IsHandoff(command):
            {
                RunHandoff(command);
                return;
            }

            case "windows":
            {
                OpenWindowsExplorer();
                return;
            }

            case CopyFileAction or "cut":
            {
                StagePaths(Panel, _menuPaths.Length > 0 ? _menuPaths : [_fileSelection.Target], command == "cut");
                break;
            }

            case RenameAction or "new" or NewTextAction or NewBitmapAction or ZipAction:
            {
                EnterFileName(command);
                return;
            }

            case WindowsPaste:
            {
                ImportCompactFiles();
                return;
            }

            case "paste":
            {
                BeginFileOperation(_move ? "move" : "copy", string.Empty);
                return;
            }

            case "cancel":
            {
                CancelTransfer();
                break;
            }
        }

        Navigate(_directory, command == "refresh", restoreSelection: true);
    }

    /// <summary>Executes file IO and posts completion to the shell.</summary>
    /// <param name="command">Operation.</param>
    /// <param name="sources">Frozen transfer paths, or a single entry for rename or creation.</param>
    /// <param name="destination">Destination folder.</param>
    /// <param name="name">New name.</param>
    /// <param name="token">Operation lifetime.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void PerformFileOperation(string command, string[] sources, string destination, string name, CancellationToken token) =>
        RunTransfer(command, sources, destination, name, new(token));

    /// <summary>Identifies commands that handle their own completion or cancellation.</summary>
    /// <param name="command">Selected action.</param>
    /// <returns>Whether to bypass normal file list refresh.</returns>
    private static bool IsHandoff(string command) => command is CopyPathAction or OpenWithAction or PropertiesAction or FolderWindowAction or NetworkAction or RecycleBinAction;

    /// <summary>Explains where to inspect a partial copy and which batch item stopped.</summary>
    /// <param name="message">Original error.</param>
    /// <param name="command">Operation that stopped.</param>
    /// <param name="sources">Ordered transfer snapshot.</param>
    /// <param name="destination">Target folder.</param>
    /// <param name="completed">Number of completed items.</param>
    /// <returns>A message for the initiating user.</returns>
    private static string DescribeFailure(string message, string command, string[] sources, string destination, int completed)
    {
        if (command == ZipAction)
        {
            return $"{message} An interrupted ZIP may leave a .partial file in {destination}.";
        }

        if (command == NewBitmapAction)
        {
            return $"{message} An interrupted bitmap may leave a .partial file in {destination}.";
        }

        if (command == "copy")
        {
            message = $"{message} Check {destination} for completed items and .VeyloraRx-*.partial copies.";
        }

        return sources.Length > 1 ? $"{completed} of {sources.Length} completed   ·   {Path.GetFileName(sources[completed])}   ·   {message}" : message;
    }

    /// <summary>Runs one operation with a shared transfer meter.</summary>
    /// <param name="command">Requested action.</param>
    /// <param name="sources">Selected paths.</param>
    /// <param name="destination">Target folder.</param>
    /// <param name="name">New name.</param>
    /// <param name="meter">Operation lifetime and progress.</param>
    private void RunTransfer(string command, string[] sources, string destination, string name, TransferMeter meter)
    {
        (string Source, string? Name) rename = (string.Empty, null);
        var completed = 0;
        string? message = null;
        try
        {
            if (command == ZipAction)
            {
                ExplorerFiles.CreateZipTracked(destination, name, sources, meter);
            }
            else
            {
                foreach (var source in sources)
                {
                    meter.Token.ThrowIfCancellationRequested();
                    PerformItem(command, source, destination, name, meter, ref rename);
                    meter.CompleteItem();
                    completed++;
                }
            }
        }
        catch (OperationCanceledException)
        {
            message = "File operation cancelled.";
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            message = error.Message;
        }

        if (message is not null)
        {
            message = DescribeFailure(message, command, sources, destination, completed);
        }

        Enqueue(() => FinishFileOperation(sources, command, completed, message, rename));
    }

    /// <summary>Executes a single non-archive item from a transfer batch.</summary>
    /// <param name="command">Operation.</param>
    /// <param name="source">Source path, empty for new items.</param>
    /// <param name="destination">Target folder.</param>
    /// <param name="name">New leaf name.</param>
    /// <param name="meter">Transfer progress and lifetime.</param>
    /// <param name="rename">A completed rename for selection tracking.</param>
    private void PerformItem(string command, string source, string destination, string name, TransferMeter meter, ref (string Source, string? Name) rename)
    {
        switch (command)
        {
            case "copy":
            {
                CopyItem(source, destination, meter);
                break;
            }

            case "move":
            {
                ExplorerFiles.Move(source, destination, meter.Token);
                break;
            }

            case RenameAction:
            {
                ExplorerFiles.Rename(source, name);
                rename = (source, name);
                break;
            }

            case ShortcutAction:
            {
                ExplorerFiles.CreateShortcut(source, destination, meter.Token);
                break;
            }

            case NewBitmapAction:
            {
                ExplorerFiles.NewBitmap(destination, name, meter);
                break;
            }

            case NewTextAction:
            {
                ExplorerFiles.NewTextFile(destination, name);
                break;
            }

            default:
            {
                ExplorerFiles.NewFolder(destination, name);
                break;
            }
        }
    }

    /// <summary>Reads the Windows selection only while a destination is available.</summary>
    private void ImportCompactFiles()
    {
        if (_folderPending || _directory.Length == 0 || _operation is not null)
        {
            return;
        }

        var error = ImportFiles(Panel, _directory);
        if (error.Length == 0)
        {
            Navigate(_directory, false);
        }
        else
        {
            _model.AddAlert(error);
        }
    }

    /// <summary>Copies borrowed shell paths without disturbing a pending private move.</summary>
    /// <param name="owner">Reader window.</param>
    /// <param name="destination">Loaded target folder.</param>
    /// <returns>An error when the selection could not be captured.</returns>
    private string ImportFiles(nint owner, string destination)
    {
        var paths = ReadFileClipboard(owner);
        if (paths.Length == 0)
        {
            return "Windows clipboard unavailable or invalid. Copy up to 1,024 files or folders and try again.";
        }

        StartTransfer("copy", paths, destination, string.Empty);
        return string.Empty;
    }

    /// <summary>Checks whether the published results can serve as a copy source.</summary>
    /// <param name="view">Current list projection.</param>
    /// <returns>Whether the index is available for copying.</returns>
    private bool CanCopyIndexed(FolderView view) => view.IsIndexed && _operation is null;

    /// <summary>Copies a complete indexed selection without disturbing an earlier batch on rejection.</summary>
    /// <param name="owner">Clipboard owner.</param>
    /// <param name="list">Selection source.</param>
    /// <param name="view">Published search results.</param>
    /// <returns>Whether a batch was staged.</returns>
    private bool StageIndexedCopy(nint owner, nint list, FolderView view)
    {
        var paths = CapturePaths(list, view, SelectedFileCount(list), true);
        if (paths.Length == 0)
        {
            return false;
        }

        StagePaths(owner, paths, false);
        return true;
    }

    /// <summary>Preserves local paste and publishes only explicit copies to Windows.</summary>
    /// <param name="owner">Source window.</param>
    /// <param name="paths">Frozen selection in list order.</param>
    /// <param name="move">Whether to keep a pending move private to this process.</param>
    private void StagePaths(nint owner, string[] paths, bool move)
    {
        _transfer = paths;
        _move = move;
        if (!move && paths.Length != 0 && !WriteFileClipboard(owner, paths))
        {
            _model.AddAlert("Windows clipboard unavailable. Paste these items in VeyloraRx or retry Copy.");
        }
    }

    /// <summary>Starts editing a new folder name or an existing item name.</summary>
    /// <param name="command">The pending name operation.</param>
    private void EnterFileName(string command)
    {
        _fileMode = command;
        var label = command switch
        {
            NewTextAction => "Create text file (.txt)",
            NewBitmapAction => "Create bitmap image (.bmp)",
            ZipAction => "Create ZIP archive (.zip)",
            RenameAction => "Rename selected item",
            _ => "Create folder",
        };
        _files = new("Enter a name", new Tile(label, FileAction, command));
        SetText(command == RenameAction ? _fileSelection.Title : string.Empty);
        _ = SetFocus(Edit);
        Refresh();
    }

    /// <summary>Freezes the selection before a menu replaces the virtual folder list.</summary>
    /// <param name="includeLocations">Allow non-transferable paths when copying text.</param>
    private void CaptureCompactSelection(bool includeLocations)
    {
        _fileSelection = _folderPending ? default : CurrentRow;
        _menuPaths = !_folderPending && _compactCount > 1 ? CapturePaths(ListWindow, _files, _compactCount, includeLocations) : [];
    }

    /// <summary>Resolves the current folder selection only after the latest query has completed.</summary>
    /// <returns>Selected folders or an empty batch during navigation.</returns>
    private string[] CompactFolders() => _folderPending ? [] : SelectedFolders(ListWindow, _files);

    /// <summary>Lists selectable ordering and presentation modes.</summary>
    /// <returns>The view menu.</returns>
    private FolderView ViewMenu() => new(
        $"Current order   ·   {_order}   ·   {(_reverseOrder ? "Reversed" : "Default")}   ·   Choose again to reverse",
        new(_compact ? "Show details" : "Compact list", FileAction, "density"),
        new("Name", "sort", nameof(FolderOrder.Name)),
        new("Date modified   ·   newest first", "sort", nameof(FolderOrder.Modified)),
        new("Size   ·   largest first", "sort", nameof(FolderOrder.Size)),
        new("File type", "sort", nameof(FolderOrder.Type)),
        new(_hidden ? "Hide hidden items" : "Show hidden items", FileAction, "hidden"));

    /// <summary>Hands the exact selected item to the Windows property sheet.</summary>
    /// <param name="owner">Window requesting the handoff.</param>
    /// <param name="row">Selection captured before switching to a menu.</param>
    /// <returns>Empty on success, otherwise a message for the invoking surface.</returns>
    private string ShowItemProperties(nint owner, in Tile row)
    {
        if (!CanShowProperties(row))
        {
            return "Select a file, folder or drive to view its properties.";
        }

        return LaunchProperties(owner, row.Target) != 0 ? string.Empty : "Windows could not show properties for the selected item.";
    }

    /// <summary>Queues one native property sheet using the shared shell worker limit.</summary>
    /// <param name="paths">Frozen entries in the selected folder.</param>
    /// <returns>Empty on dispatch, otherwise the immediate selection error.</returns>
    private string ShowBatchProperties(string[] paths)
    {
        if (paths.Length < 2 || !ExplorerHandoff.IsCompleted)
        {
            return "Select 2 to 1,024 items and finish any open Windows selection dialog.";
        }

        var token = _lifetime.Token;

        // The asynchronous shell sheet can outlive this call. A short-lived STA would disconnect its data object.
        ExplorerHandoff = Task.Run(() =>
        {
            try
            {
                if (!ExplorerSelection.Properties(paths, PresentProperties, token))
                {
                    Enqueue(() => _model.AddAlert("Windows could not show combined properties. Select items in the same folder."));
                }
            }
            catch (Exception error)
            {
                Enqueue(() => _model.AddAlert($"Windows property sheet failed. {error.Message}"));
            }
        });

        return string.Empty;
    }

    /// <summary>Uses the selection frozen when compact Actions opened.</summary>
    /// <param name="fromPopup">Whether the context menu captured the selection directly.</param>
    private void OpenWindowsExplorer(bool fromPopup = false)
    {
        var paths = CanShowProperties(_fileSelection) ? [_fileSelection.Target] : _menuPaths;
        if ((fromPopup || _fileMode == "menu") && QueueExplorer(paths, _directory))
        {
            State.Close();
            return;
        }

        OpenTarget(_directory.Length == 0 ? ExplorerPath : _directory);
    }

    /// <summary>Resolves selections without blocking the desktop pump or starting unbounded workers.</summary>
    /// <param name="paths">Selection captured from one view.</param>
    /// <param name="directory">Location to open if the shell cannot select every item.</param>
    /// <returns>Whether the selection was queued.</returns>
    private bool QueueExplorer(string[] paths, string directory)
    {
        if (paths.Length == 0 || !ExplorerHandoff.IsCompleted)
        {
            return false;
        }

        var token = _lifetime.Token;
        ExplorerHandoff = Task.Run(() =>
        {
            if (!ExplorerSelection.Open(paths, SelectInExplorer, token))
            {
                Enqueue(() =>
                {
                    if (LaunchFile(Bar, directory.Length == 0 ? ExplorerPath : directory) == 0)
                    {
                        _model.AddAlert("Windows could not open the selected location.");
                    }
                });
            }
        });
        return true;
    }

    /// <summary>Uses the selection frozen before opening the compact menu.</summary>
    /// <param name="command">Selected handoff action.</param>
    private void RunHandoff(string command)
    {
        var result = command switch
        {
            NetworkAction or RecycleBinAction => OpenShellPlace(command),
            CopyPathAction => CopyCompactPaths(),
            OpenWithAction => ShowOpenWith(Panel, _fileSelection),
            PropertiesAction => _menuPaths.Length > 1 ? ShowBatchProperties(_menuPaths) : ShowItemProperties(Bar, _fileSelection),
            _ => OpenFolderWindow(_menuFolders),
        };
        if (result is not null)
        {
            CompleteHandoff(result);
        }
    }

    /// <summary>Hands a registered virtual location to Windows without changing folder history.</summary>
    /// <param name="id">Control identifier from the Windows folder catalog.</param>
    /// <returns>Empty on success or a user-facing error.</returns>
    private string OpenShellPlace(string id)
    {
        try
        {
            ExecuteControl(id);
            return string.Empty;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "Windows could not open this location.";
        }
    }

    /// <summary>Closes the compact panel on success or presents the handoff error.</summary>
    /// <param name="error">An empty string on success.</param>
    private void CompleteHandoff(string error)
    {
        if (error.Length == 0)
        {
            State.Close();
        }
        else
        {
            _model.AddAlert(error);
            Open(ShellPage.Notifications);
        }
    }

    /// <summary>Contextual commands for the selected entry and folder.</summary>
    /// <returns>The actions menu.</returns>
    private FolderView ActionMenu()
    {
        var commands = new List<Tile>();
        if (_operation is not null)
        {
            commands.Add(new("Cancel file operation", FileAction, "cancel"));
        }
        else if (_menuOrigin.View is { IsIndexed: true })
        {
            if (_menuPaths.Length > 0 || CanShowProperties(_fileSelection))
            {
                commands.Add(new("Copy", FileAction, CopyFileAction));
            }
        }
        else if (_menuOrigin.View is not null)
        {
            AddOperations(commands);
        }

        commands.Add(new("Network", FileAction, NetworkAction));
        commands.Add(new("Recycle Bin", FileAction, RecycleBinAction));
        AddPathCommands(commands);

        if (_menuFolders.Length > 0)
        {
            commands.Add(new("Open in new window", FileAction, FolderWindowAction));
        }

        commands.Add(new("Connected drives", BrowseItem, string.Empty));
        commands.Add(new("Search connected drives", "prefix", "/"));
        commands.Add(new("Refresh", FileAction, "refresh"));
        commands.Add(new("Open in Windows File Explorer", FileAction, "windows"));
        var cue = _compactCount > MaximumItems ? "Select up to 1,024 items or use Windows Explorer." : _fileSelection.Title ?? "File actions";
        return new(cue, [.. commands]);
    }

    /// <summary>Adds actions that use paths without staging a file transfer.</summary>
    /// <param name="commands">Compact command list.</param>
    private void AddPathCommands(List<Tile> commands)
    {
        if (CanShowProperties(_fileSelection))
        {
            commands.Add(new("Properties", FileAction, PropertiesAction));
            commands.Add(new("Copy as path", FileAction, CopyPathAction));
            if (_fileSelection.Verb == FileItem)
            {
                commands.Add(new("Open with…", FileAction, OpenWithAction));
            }
        }

        if (_menuPaths.Length == 0)
        {
            return;
        }

        commands.Add(new("Properties", FileAction, PropertiesAction));
        commands.Add(new("Copy as path", FileAction, CopyPathAction));
    }

    /// <summary>Adds supported file operations.</summary>
    /// <param name="commands">Target menu.</param>
    private void AddOperations(List<Tile> commands)
    {
        if (_transfer.Length != 0)
        {
            var label = _transfer.Length == 1 ? Path.GetFileName(_transfer[0]) : $"{_transfer.Length:N0} items";
            commands.Add(new($"Paste here   ·   {label}", FileAction, "paste"));
        }

        if (_menuPaths.Length > 0)
        {
            commands.Add(new($"Copy {_menuPaths.Length:N0} items", FileAction, CopyFileAction));
            commands.Add(new($"Move {_menuPaths.Length:N0} items", FileAction, "cut"));
        }
        else if (_fileSelection.Target?.Length > 0)
        {
            commands.Add(new(_fileSelection.Verb == FileItem ? "Copy file" : "Copy folder", FileAction, CopyFileAction));
            commands.Add(new("Move to another folder", FileAction, "cut"));
            commands.Add(new("Rename", FileAction, RenameAction));
        }

        commands.Add(new("New folder", FileAction, "new"));
        commands.Add(new("New text file", FileAction, NewTextAction));
        AddArchiveAction(commands);
        if (_folderPending || _files.Directory.Length == 0)
        {
            return;
        }

        commands.Add(new("New bitmap image", FileAction, NewBitmapAction));
        commands.Add(new("Copy from Windows clipboard   ·   Ctrl+Shift+V", FileAction, WindowsPaste));
    }

    /// <summary>Offers archive creation for a fully captured selection or an empty folder.</summary>
    /// <param name="commands">File actions menu.</param>
    private void AddArchiveAction(List<Tile> commands)
    {
        if (_folderPending || _compactCount > MaximumItems)
        {
            return;
        }

        var archive = _menuPaths.Length > 0 || !string.IsNullOrEmpty(_fileSelection.Target) ? "Compress to ZIP…" : "New ZIP archive…";
        commands.Add(new(archive, FileAction, ZipAction));
    }

    /// <summary>Executes a file page selection or a typed directory path.</summary>
    /// <param name="row">Current selection.</param>
    private void FileChoice(in Tile row)
    {
        if (_fileMode is RenameAction or "new" or NewTextAction or NewBitmapAction or ZipAction)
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
        if (row.Verb == BrowseItem)
        {
            Navigate(row.Target);
        }
        else if (row.Verb == FileItem)
        {
            OpenTarget(row.Target);
        }
        else if (row.Verb == "sort")
        {
            var order = Enum.Parse<FolderOrder>(row.Target);
            _reverseOrder = order == _order && !_reverseOrder;
            _order = order;
            Navigate(_directory, false, restoreSelection: true);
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
        var source = command switch
        {
            ZipAction => !string.IsNullOrEmpty(_fileSelection.Target) ? [_fileSelection.Target] : _menuPaths,
            RenameAction => [_fileSelection.Target],
            "new" or NewTextAction or NewBitmapAction => [string.Empty],
            _ => _transfer,
        };
        var destination = _directory;
        StartTransfer(command, source, destination, name);
        Navigate(destination, false);
    }

    /// <summary>Runs the same no-overwrite transfer for either file surface.</summary>
    /// <param name="command">Operation identifier.</param>
    /// <param name="source">Selected source.</param>
    /// <param name="destination">Target directory.</param>
    /// <param name="name">New leaf name.</param>
    private void StartTransfer(string command, string[] source, string destination, string name)
    {
        if (_operation is not null)
        {
            _model.AddAlert("A file operation is already in progress. Wait for it to finish and try again.");
            return;
        }

        _renamingFolder = command == RenameAction ? destination : null;
        _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var meter = BeginProgress(command, source.Length, _operation.Token);
        FileOperation = Task.Run(() => RunTransfer(command, source, destination, name, meter), CancellationToken.None);
    }

    /// <summary>Skips completed roots on the next paste without touching a newer or imported selection.</summary>
    /// <param name="sources">Frozen worker selection.</param>
    /// <param name="completed">Number of published items.</param>
    private void ConsumeTransfer(string[] sources, int completed)
    {
        if (completed > 0 && ReferenceEquals(sources, _transfer))
        {
            _transfer = sources[completed..];
        }
    }

    /// <summary>Signals an immediate re-read and communicates failures without blocking the UI.</summary>
    /// <param name="sources">Transfer snapshot at submission.</param>
    /// <param name="command">Operation that finished.</param>
    /// <param name="completed">Number of fully published roots.</param>
    /// <param name="message">Failure reason, if any.</param>
    /// <param name="rename">Confirmed rename paths, if any.</param>
    private void FinishFileOperation(string[] sources, string command, int completed, string? message, (string Source, string? Name) rename)
    {
        _operation?.Dispose();
        _operation = null;
        EndProgress();
        _storage?.Invalidate();
        if (command == "move" || (command == "copy" && message is not null))
        {
            ConsumeTransfer(sources, completed);
        }

        if (message is not null)
        {
            _model.AddAlert(message);
        }

        _renamingFolder = null;
        _files.FollowRename(rename.Source, rename.Name);
        _menuOrigin.View?.FollowRename(rename.Source, rename.Name);
        if (_feed is not null)
        {
            _folderRevision = _feed.RefreshAfterTransfer();
        }

        _transferCompletion.OnNext((message, rename.Source, rename.Name));
    }
}
