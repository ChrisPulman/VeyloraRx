// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises the explorer using only temporary files on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Virtual list count query.</summary>
    private const uint FileCountMessage = 0x18B;

    /// <summary>Initial folder and file count.</summary>
    private const int InitialFileCount = 2;

    /// <summary>Compact row height.</summary>
    private const int CompactFileHeight = 32;

    /// <summary>Size after moving a file into the root.</summary>
    private const int MovedFileCount = 3;

    /// <summary>Size after creating another directory.</summary>
    private const int CreatedFileCount = 4;

    /// <summary>Hidden-items menu position.</summary>
    private const int HiddenFileOption = 5;

    /// <summary>File page semantic identifier.</summary>
    private const string FilesPageName = "Files";

    /// <summary>Shared paste action.</summary>
    private const string PasteCommand = "paste";

    /// <summary>Renamed fixture filename.</summary>
    private const string RenamedFileName = "Renamed.txt";

    /// <summary>Created fixture directory name.</summary>
    private const string CreatedFolderName = "Created";

    /// <summary>Verifies navigation, query projection, presentation modes and native controls.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IsolatedFileNavigation()
    {
        var trace = await SessionTrace(CheckFileNavigation);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Copies a folder from the compact action menu to another directory.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactFolderCopy()
    {
        var trace = await SessionTrace(CheckCompactFolderCopy);
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Verifies contextual menus, local copy, move, rename and new folder commands.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IsolatedFileOperations()
    {
        var trace = await SessionTrace(CheckFileOperations);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Verifies stale snapshots, cancellation and failed IO remain within the host.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IsolatedFileFailures()
    {
        var trace = await SessionTrace(CheckFileFailures);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Verifies operation cancellation, empty selection menus and completion after leaving Files.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IsolatedFileCommandEdges()
    {
        var trace = await SessionTrace(CheckFileCommandEdges);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks file-specific semantic captions.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FileSemanticLabels()
    {
        var file = new Tile("Example", "file", "example.txt");
        var folder = new Tile("Example", "browse", "example");
        await Assert.That(Palette.CategoryTitle(file)).IsEqualTo("FILE");
        await Assert.That(Palette.CategoryTitle(folder)).IsEqualTo("FOLDER");
        await Assert.That(TileText.Hint(file)).IsEqualTo(file.Target);
        await Assert.That(TileText.Hint(folder)).IsEqualTo(folder.Target);
        await Assert.That(TileText.PageIcon(FilesPageName)).IsEqualTo("\uE8B7");
        await Assert.That(TileText.Icon(folder)).IsEqualTo("\uE8B7");
        await Assert.That(TileText.Hint(new(FilesPageName, "open", FilesPageName))).IsEqualTo("Browse connected drives. Choose a folder or type a path, then use View and Actions.");
    }

    /// <summary>Checks a second selection of Name reverses only the file group in compact Files.</summary>
    /// <returns>Results from a private desktop.</returns>
    [Test]
    public async Task CompactReverseOrder()
    {
        var result = await SessionTrace(CheckCompactOrder);
        await Assert.That(result).IsEqualTo("True|True");
    }

    /// <summary>Uses the injected launch boundary to observe the first file after each sort.</summary>
    /// <returns>Observed file choices.</returns>
    private static List<string> CheckCompactOrder()
    {
        using var fixture = new FilesFixture();
        var last = Path.Combine(fixture.Data, "Zulu.txt");
        File.WriteAllText(last, "z");
        fixture.Open();
        var trace = new List<string>();
        foreach (var expected in new[] { last, fixture.File })
        {
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(MovedFileCount);
            fixture.Host.FileToolbar(Desktop.ViewButton);
            fixture.Choose(1);
            fixture.Wait(MovedFileCount);
            fixture.Choose(1);
            trace.Add((fixture.Launches[^1] == expected).ToString());
            fixture.Open(MovedFileCount);
        }

        return trace;
    }

    /// <summary>Drives the virtual list and toolbar without displaying the desktop.</summary>
    /// <returns>Observable navigation results.</returns>
    private static List<string> CheckFileNavigation()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var model = fixture.Model;
        host.FileToolbar(Desktop.UpButton);
        fixture.Open();
        var trace = new List<string> { (fixture.Count == 1).ToString() };
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        trace.Add((IsWindowVisible(GetDlgItem(host.Panel, ResultsControl)) == 0).ToString());
        trace.Add((IsWindowVisible(GetDlgItem(host.Panel, Desktop.ViewButton)) != 0).ToString());
        model.State.SetQuery("Alpha");
        fixture.Choose(0);
        fixture.Wait(1);
        trace.Add((fixture.Count == 1).ToString());
        model.State.SetQuery(string.Empty);
        fixture.Wait(InitialFileCount);
        fixture.Choose(0);
        fixture.Wait(0);
        host.FileToolbar(Desktop.UpButton);
        fixture.Wait(InitialFileCount);
        trace.Add((fixture.Count == 2).ToString());
        host.FileToolbar(Desktop.ViewButton);
        trace.Add((fixture.Count == 6).ToString());
        model.State.SetQuery("menu remains");
        trace.Add((fixture.Count == 6).ToString());
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        trace.Add((SendMessage(fixture.List, 0x1A1, 0, 0) == CompactFileHeight).ToString());
        host.FileToolbar(Desktop.ViewButton);
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        trace.Add((SendMessage(fixture.List, 0x1A1, 0, 0) > CompactFileHeight).ToString());
        foreach (var index in new[] { 1, InitialFileCount, MovedFileCount, CreatedFileCount, HiddenFileOption, HiddenFileOption })
        {
            host.FileToolbar(Desktop.ViewButton);
            fixture.Choose(index);
            fixture.Wait(InitialFileCount);
        }

        model.State.Open(ShellPage.Search);
        trace.Add((IsWindowVisible(fixture.List) == 0).ToString());
        fixture.Open(InitialFileCount);
        _ = UpdateWindow(host.Panel);
        _ = UpdateWindow(fixture.List);
        trace.Add((IsWindowVisible(fixture.List) != 0).ToString());
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(fixture.Count - MovedFileCount);
        trace.Add((model.State.Page == ShellPage.Search && model.State.Query == "/").ToString());
        return trace;
    }

    /// <summary>Uses the same public command route as native list activation.</summary>
    /// <returns>Observable file operation results.</returns>
    private static List<string> CheckFileOperations()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        host.FileToolbar(Desktop.FilesButton);
        const int DriveActions = 9;
        var trace = new List<string> { (fixture.Count == DriveActions).ToString() };
        fixture.Choose(fixture.Count - CreatedFileCount);
        fixture.Wait(1);
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(1);
        host.FileToolbar(Desktop.FilesButton);
        const int FileActions = 17;
        trace.Add((fixture.Count == FileActions).ToString());
        host.FileCommand("copy-file");
        fixture.Wait(InitialFileCount);
        host.Navigate(fixture.Child);
        fixture.Wait(0);
        host.FileToolbar(Desktop.FilesButton);
        const int PasteActions = 12;
        trace.Add((fixture.Count == PasteActions).ToString());
        host.FileCommand(PasteCommand);
        fixture.Complete();
        trace.Add(File.Exists(Path.Combine(fixture.Child, "Alpha.txt")).ToString());
        fixture.Wait(1);
        fixture.Model.State.Select(0);
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("rename");
        fixture.Model.State.SetQuery(RenamedFileName);
        fixture.Choose(0);
        fixture.Complete();
        trace.Add(File.Exists(Path.Combine(fixture.Child, RenamedFileName)).ToString());
        fixture.Wait(1, Path.Combine(fixture.Child, RenamedFileName));
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("cut");
        fixture.Wait(1);
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        host.FileCommand(PasteCommand);
        fixture.Complete();
        trace.Add((File.Exists(Path.Combine(fixture.Data, RenamedFileName)) && !File.Exists(Path.Combine(fixture.Child, RenamedFileName))).ToString());
        fixture.Wait(MovedFileCount);
        host.FileCommand("new");
        fixture.Model.State.SetQuery(CreatedFolderName);
        fixture.Choose(0);
        fixture.Complete();
        trace.Add(Directory.Exists(Path.Combine(fixture.Data, CreatedFolderName)).ToString());
        fixture.Wait(CreatedFileCount);
        fixture.Model.State.SetQuery(Path.Combine(fixture.Data, CreatedFolderName));
        fixture.Choose(0);
        fixture.Wait(0);
        host.FileCommand("windows");
        trace.Add((fixture.Launches.Count == 1 && fixture.Launches[0] == Path.Combine(fixture.Data, CreatedFolderName)).ToString());
        return trace;
    }

    /// <summary>Stages the first folder and checks copied contents and conflict handling.</summary>
    /// <returns>Observed transfer results.</returns>
    private static List<string> CheckCompactFolderCopy()
    {
        using var fixture = new FilesFixture();
        var destination = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(fixture.Data), CreatedFolderName)).FullName;
        File.WriteAllText(Path.Join(fixture.Child, RenamedFileName), BatchContents);
        fixture.Open();
        var host = fixture.Host;
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(0);
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        host.Navigate(destination);
        fixture.Wait(0);
        host.FileCommand(PasteCommand);
        fixture.Complete();
        var copied = Path.Join(destination, Path.GetFileName(fixture.Child), RenamedFileName);
        var trace = new List<string> { (File.ReadAllText(copied) == BatchContents).ToString() };
        host.FileCommand(PasteCommand);
        fixture.Complete();
        trace.Add((fixture.Model.Alerts.Count == 1 && File.ReadAllText(copied) == BatchContents).ToString());
        return trace;
    }

    /// <summary>Rejects results from prior requests and reports operation errors asynchronously.</summary>
    /// <returns>Observable failure and stale-result behavior.</returns>
    private static List<string> CheckFileFailures()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var stale = new FolderView("obsolete", new Tile("Wrong", "none", string.Empty), new Tile("Wrong", "none", string.Empty));
        host.PublishFiles(0, stale, CancellationToken.None);
        var trace = new List<string> { (fixture.Count == 1).ToString() };
        host.PublishFiles(fixture.Revision, stale, cancelled.Token);
        trace.Add((fixture.Count == 1).ToString());
        host.FileToolbar(Desktop.ViewButton);
        host.PublishFiles(fixture.Revision, stale, CancellationToken.None);
        trace.Add((fixture.Count == 6).ToString());
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        host.PerformFileOperation("copy", [fixture.File], fixture.Child, string.Empty, cancelled.Token);
        host.Drain();
        trace.Add((fixture.Model.Alerts.Count == 1).ToString());
        host.PerformFileOperation("copy", [Path.Combine(fixture.Data, "missing.txt")], fixture.Child, string.Empty, CancellationToken.None);
        host.Drain();
        trace.Add((fixture.Model.Alerts.Count == 2).ToString());
        host.PerformFileOperation("new", [string.Empty], fixture.Data, "bad/name", CancellationToken.None);
        host.Drain();
        trace.Add((fixture.Model.Alerts.Count == 3).ToString());
        host.Navigate(Path.Combine(fixture.Data, "unavailable"));
        fixture.Wait(1);
        fixture.Choose(0);
        fixture.Wait(1);
        trace.Add((fixture.Model.State.Page == ShellPage.Files).ToString());
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(1);
        _ = UpdateWindow(host.Panel);
        fixture.Model.State.SetQuery("stale");
        fixture.Choose(1);
        host.FileToolbar(Desktop.FilesButton);
        const int NavigationOnly = 6;
        trace.Add((fixture.Count == NavigationOnly && !HasIndexedWrite(fixture) && fixture.Launches.Count == 0).ToString());
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Choose(1);
        trace.Add((fixture.Launches.Count == 1 && fixture.Launches[0] == fixture.File).ToString());
        return trace;
    }

    /// <summary>Exercises commands whose subject or page can change while IO completes.</summary>
    /// <returns>Observable command outcomes.</returns>
    private static List<string> CheckFileCommandEdges()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        host.FileCommand("cancel");
        host.FileToolbar(Desktop.UpButton);
        fixture.Wait(1);
        host.PublishFiles(fixture.Revision, new("No action", new Tile("No action", "none", string.Empty)), CancellationToken.None);
        fixture.Choose(0);
        var trace = new List<string> { (fixture.Count == 1).ToString() };
        host.FileCommand("windows");
        trace.Add((fixture.Launches.Count == 1 && Path.GetFileName(fixture.Launches[0]) == "explorer.exe").ToString());
        fixture.Open();
        host.Navigate(fixture.Child);
        fixture.Wait(0);
        host.FileToolbar(Desktop.FilesButton);
        const int EmptyFolderActions = 11;
        trace.Add((fixture.Count == EmptyFolderActions).ToString());
        host.FileToolbar(Desktop.ViewButton);
        trace.Add((fixture.Count == 6).ToString());
        host.FileCommand("new");
        fixture.Model.State.SetQuery("Cancelled folder");
        fixture.Choose(0);
        host.FileToolbar(Desktop.FilesButton);
        trace.Add((fixture.Count == 7).ToString());
        host.FileCommand("cancel");
        fixture.Model.State.Open(ShellPage.Search);
        fixture.Complete();
        host.PerformFileOperation("new", [string.Empty], fixture.Data, "After page", CancellationToken.None);
        host.Drain();
        trace.Add((Directory.Exists(Path.Combine(fixture.Data, "After page")) && fixture.Model.State.Page == ShellPage.Search).ToString());
        return trace;
    }

    /// <summary>Composes a file host with a single temporary drive and recording activation.</summary>
    private sealed class FilesFixture : IDisposable
    {
        /// <summary>Local state and fixture contents.</summary>
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VeyloraRx-files-ui-");

        /// <summary>Recovery boundary incapable of taking over Windows.</summary>
        private readonly RecoverySession _recovery = new(new NoTakeover());

        /// <summary>Latest worker generation.</summary>
        private long _revision;

        /// <summary>Initializes a new instance of the <see cref="FilesFixture"/> class.</summary>
        /// <param name="catalog">Optional shared drive fixture.</param>
        /// <param name="cloud">Optional local sync roots.</param>
        /// <param name="reveal">Optional independent emergency request.</param>
        /// <param name="copy">Optional worker-side copy operation.</param>
        /// <param name="drag">Optional isolated OLE drag loop.</param>
        internal FilesFixture(
            DriveCatalog? catalog = null,
            Func<Tile[]>? cloud = null,
            EventWaitHandle? reveal = null,
            Action<string, string, Windows.TransferMeter>? copy = null,
            Func<string[], bool, FileDragSource, string>? drag = null)
        {
            Data = Directory.CreateDirectory(Path.Combine(_root.FullName, "Data")).FullName;
            Child = Directory.CreateDirectory(Path.Combine(Data, "A folder")).FullName;
            File = Path.Combine(Data, "Alpha.txt");
            System.IO.File.WriteAllText(File, "isolated data");
            Model = new(_root.FullName, _root.FullName);
            Host = new(Model, _recovery)
            {
                DragFiles = drag ?? FileDrag.Start,
                CopyItem = copy ?? Windows.ExplorerFiles.CopyTracked,
                EnumerateDisplays = static () => [FixtureScreens().Primary],
                ReadFileClipboard = owner =>
                {
                    FileReads.Add(owner);
                    return [.. ClipboardPaths];
                },
                WriteFileClipboard = (owner, paths) =>
                {
                    FileWrites.Add((owner, paths.ToArray()));
                    return !ClipboardBusy;
                },
                WriteClipboard = (owner, text) =>
                {
                    PathWrites.Add((owner, text));
                    return !ClipboardBusy;
                },
                RevealRequest = reveal,
                CreateFileMenu = () => FailPopup ? 0 : CreatePopupMenu(),
                TrackFileMenu = (menu, _, x, y, owner, _) => Popup(menu, x, y, owner),
                ExecuteControl = RecordPlace,
                LaunchFile = (_, path) => RecordLaunch(path),
                SelectInExplorer = (folder, count, items, flags) => SelectItems(folder, count, items, flags),
                PresentProperties = (data, flags) => ShowBatch(data, flags),
                LaunchProperties = RecordPropertyRequest,
                ChooseApplication = (owner, request) =>
                {
                    var path = Marshal.PtrToStringUni(Marshal.ReadIntPtr(request));
                    OpenWithRequests.Add((owner, path, Marshal.ReadIntPtr(request, IntPtr.Size), Marshal.ReadInt32(request, IntPtr.Size + IntPtr.Size)));
                    return PickerResult;
                },
                Drives = catalog,
                CloudFolders = cloud ?? (static () => []),
                KeyState = key => (ControlDown && key == 0x11) || (ShiftDown && key == 0x10) || (AltDown && key == 0x12) || (WindowsDown && key == 0x5B) ? (short)-1 : (short)0,
                CreateFeed = publish => FailFeed ? throw FeedFailure : new((revision, view) =>
                {
                    publish(revision, view);
                    _ = Interlocked.Exchange(ref _revision, revision);
                })
                { Roots = () => [Data] },
            };
            Host.Prepare(true);
        }

        /// <summary>Gets or sets a value indicating whether allocation fails.</summary>
        internal bool FailPopup { get; set; }

        /// <summary>Gets or sets the menu choice on the desktop thread.</summary>
        internal Func<nint, int, int, nint, int> Popup { get; set; } = static (_, _, _, _) => 0;

        /// <summary>Gets the isolated host.</summary>
        internal Desktop Host { get; }

        /// <summary>Gets the isolated model.</summary>
        internal ShellModel Model { get; }

        /// <summary>Gets the approved fake drive.</summary>
        internal string Data { get; }

        /// <summary>Gets the initially empty child.</summary>
        internal string Child { get; }

        /// <summary>Gets the original fixture file.</summary>
        internal string File { get; }

        /// <summary>Gets the current list handle.</summary>
        internal nint List => GetDlgItem(Host.Panel, Desktop.FolderList);

        /// <summary>Gets the virtual row count.</summary>
        internal int Count => (int)SendMessage(List, FileCountMessage, 0, 0);

        /// <summary>Gets the last delivered worker revision.</summary>
        internal long Revision => Volatile.Read(ref _revision);

        /// <summary>Gets simulated external files.</summary>
        internal List<string> ClipboardPaths { get; } = [];

        /// <summary>Gets reader windows for external imports.</summary>
        internal List<nint> FileReads { get; } = [];

        /// <summary>Gets the paths passed to the simulated Windows file clipboard.</summary>
        internal List<(nint Owner, string[] Paths)> FileWrites { get; } = [];

        /// <summary>Gets the text passed to the clipboard boundary.</summary>
        internal List<(nint Owner, string Text)> PathWrites { get; } = [];

        /// <summary>Gets or sets whether the clipboard is unavailable.</summary>
        internal bool ClipboardBusy { get; set; }

        /// <summary>Gets recorded file handoffs.</summary>
        internal List<string> Launches { get; } = [];

        /// <summary>Gets the native chooser inputs while the file path is pinned.</summary>
        internal List<(nint Owner, string? Path, nint ClassName, int Flags)> OpenWithRequests { get; } = [];

        /// <summary>Gets or sets the simulated chooser HRESULT.</summary>
        internal int PickerResult { get; set; }

        /// <summary>Gets Properties requests without opening any real property sheets.</summary>
        internal List<(nint Owner, string Path)> PropertyRequests { get; } = [];

        /// <summary>Gets or sets a value indicating whether Control is held.</summary>
        internal bool ControlDown { get; set; }

        /// <summary>Gets or sets a value indicating whether Shift is held.</summary>
        internal bool ShiftDown { get; set; }

        /// <summary>Gets or sets whether the Windows key is held.</summary>
        internal bool WindowsDown { get; set; }

        /// <summary>Gets or sets the Alt state at the start of a drag.</summary>
        internal bool AltDown { get; set; }

        /// <summary>Gets the virtual folders sent to Windows.</summary>
        internal List<string> PlaceRequests { get; } = [];

        /// <summary>Gets or sets a value indicating whether a requested launch should fail.</summary>
        internal bool FailLaunch { get; set; }

        /// <summary>Gets or sets the isolated Explorer selection endpoint.</summary>
        internal Func<nint, uint, nint, uint, int> SelectItems { get; set; } = static (_, _, _, _) => 0;

        /// <summary>Gets or sets the merged property sheet callback.</summary>
        internal Func<nint, uint, int> ShowBatch { get; set; } = static (_, _) => 0;

        /// <summary>Gets or sets a value indicating whether the next feed creation fails.</summary>
        internal bool FailFeed { get; set; }

        /// <summary>Gets or sets the simulated error during file window setup.</summary>
        internal Exception FeedFailure { get; set; } = new IOException();

        /// <inheritdoc/>
        public void Dispose()
        {
            Host.Dispose();
            _recovery.Dispose();
            Model.Dispose();
            _root.Delete(true);
        }

        /// <summary>Finishes the active cache commit before the test releases its temporary volume.</summary>
        /// <exception cref="TimeoutException">The drive worker did not release its database in time.</exception>
        /// <exception cref="InvalidOperationException">The drive worker faulted or was cancelled.</exception>
        internal void StopIndex()
        {
            var worker = Host.DriveWorker;
            Host.Drives!.Stop();
            if (!SpinWait.SpinUntil(() => worker.IsCompleted, WorkerTimeoutMilliseconds))
            {
                throw new TimeoutException("The index worker still owns the fixture cache.");
            }

            if (!worker.IsCompletedSuccessfully)
            {
                throw new InvalidOperationException("The index worker did not finish successfully.", worker.Exception);
            }
        }

        /// <summary>Opens the file page and waits for its retained location.</summary>
        /// <param name="count">Expected rows at the retained location.</param>
        internal void Open(int count = 1)
        {
            Model.State.Open(ShellPage.Files);
            Wait(count);
        }

        /// <summary>Activates a compact file command independently of its menu position.</summary>
        /// <param name="command">Action identifier.</param>
        /// <exception cref="InvalidOperationException">The action was not offered.</exception>
        internal void ChooseAction(string command)
        {
            for (var index = 0; index < Count; index++)
            {
                if (Host.ResultAt(index).Target != command)
                {
                    continue;
                }

                Choose(index);
                return;
            }

            throw new InvalidOperationException($"Missing file command {command}.");
        }

        /// <summary>Activates one owner-data list position.</summary>
        /// <param name="index">Selected position.</param>
        internal void Choose(int index)
        {
            const nuint FileDoubleClick = 0x200CA;
            Model.State.Select(index);
            _ = SendMessage(List, SetBrowserSelection, 0, -1);
            _ = SendMessage(List, SetBrowserSelection, 1, index);
            _ = SendMessage(Host.Panel, CommandMessage, FileDoubleClick, 0);
        }

        /// <summary>Drains prepared worker snapshots until the expected virtual count is visible.</summary>
        /// <param name="count">Expected rows.</param>
        /// <param name="firstPath">Required first row after a same-count refresh.</param>
        /// <exception cref="TimeoutException">The worker failed to publish in time.</exception>
        internal void Wait(int count, string? firstPath = null)
        {
            const int TimeoutSeconds = 5;
            if (!SpinWait.SpinUntil(
                () =>
            {
                Host.Drain();
                return Count == count && (firstPath is null || Host.ResultAt(0).Target == firstPath);
            },
                TimeSpan.FromSeconds(TimeoutSeconds)))
            {
                throw new TimeoutException("The isolated folder did not publish its expected rows.");
            }
        }

        /// <summary>Waits for file IO without executing the host on another thread.</summary>
        /// <exception cref="TimeoutException">The operation failed to finish in time.</exception>
        internal void Complete()
        {
            const int TimeoutSeconds = 5;
            if (!SpinWait.SpinUntil(() => Host.FileOperation.IsCompleted, TimeSpan.FromSeconds(TimeoutSeconds)))
            {
                throw new TimeoutException("The isolated file operation did not finish.");
            }

            Host.Drain();
        }

        /// <summary>Records a native place request and simulates unavailable routes.</summary>
        /// <param name="id">Requested route.</param>
        /// <exception cref="System.ComponentModel.Win32Exception">The fixture rejects the launch.</exception>
        private void RecordPlace(string id)
        {
            PlaceRequests.Add(id);
            if (FailLaunch)
            {
                throw new System.ComponentModel.Win32Exception();
            }
        }

        /// <summary>Captures a property sheet request without opening Windows UI.</summary>
        /// <param name="owner">Owning frame.</param>
        /// <param name="path">Selected path.</param>
        /// <returns>Simulated launch status.</returns>
        private int RecordPropertyRequest(nint owner, string path)
        {
            PropertyRequests.Add((owner, path));
            return FailLaunch ? 0 : 1;
        }

        /// <summary>Records a handoff without starting Windows applications.</summary>
        /// <param name="path">Approved target.</param>
        /// <returns>A successful native-style result.</returns>
        private int RecordLaunch(string path)
        {
            Launches.Add(path);
            return FailLaunch ? 0 : 1;
        }
    }
}
