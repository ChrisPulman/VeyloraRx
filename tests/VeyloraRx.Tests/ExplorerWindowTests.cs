// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;
using Browser = VeyloraRx.Desktop.ExplorerWindow;

namespace VeyloraRx.Tests;

/// <summary>Exercises modeless file windows without touching the interactive desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Navigation verb for synthetic sync roots.</summary>
    private const string BrowseLocation = "browse";

    /// <summary>Address entry ID.</summary>
    private const int LocationBox = 204;

    /// <summary>Search entry ID.</summary>
    private const int BrowserSearch = 200;

    /// <summary>Known contents of the second transfer source.</summary>
    private const string BatchContents = "batch contents";

    /// <summary>Extended ListBox selection.</summary>
    private const uint SetBrowserSelection = 0x185;

    /// <summary>Physical Enter.</summary>
    private const int SubmitKey = 13;

    /// <summary>Wait bound for asynchronous operations.</summary>
    private const int BrowserTimeout = 10;

    /// <summary>Verifies selection ownership, keyboard repeat protection and failed shell handoffs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FileProperties()
    {
        await Assert.That(static () => ShellLaunch.Properties(0, string.Empty)).Throws<ArgumentException>();
        await Assert.That(static () => ShellLaunch.Open(0, null!)).Throws<ArgumentNullException>();
        await Assert.That(Desktop.CanShowProperties(new("Relative", "file", "relative.txt"))).IsFalse();
        await Assert.That(Desktop.CanShowProperties(new("Invalid", BrowseLocation, "C:\\Name\0suffix"))).IsFalse();
        await Assert.That(Desktop.CanShowProperties(new("Network", BrowseLocation, @"\\server\share\path"))).IsTrue();
        var trace = await SessionTrace(CheckProperties);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks independent row layouts, selection and scaling.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ContentRows()
    {
        var trace = await SessionTrace(TraceContentRows);
        await Assert.That(trace).IsEqualTo("38|30|62|View (Content)|38|93|34|View (List)|51|74|View (Tiles)|111|84|1|1");
    }

    /// <summary>Exercises modeless windows, DPI changes, history and input routing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IndependentExplorers()
    {
        var trace = await SessionTrace(CheckIndependent);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks isolated file transfers and launch failures.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BrowserCommands()
    {
        var trace = await SessionTrace(CheckBrowserCommands);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Verifies real extended selection and shared batch transfer on a private desktop.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BatchSelection()
    {
        var empty = new FolderView(string.Empty);
        await Assert.That(empty.TransferPaths([]).Length).IsEqualTo(0);
        var trace = await SessionTrace(CheckBatchSelection);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Retries only unfinished roots without overwriting a conflicting file.</summary>
    /// <param name="move">Whether to cut instead of copying.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BatchConflict(bool move)
    {
        var trace = await SessionTrace(() => CheckBatchConflict(move));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Shares one persisted index and observes external changes in two search views.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SharedExplorerIndex()
    {
        var trace = await SessionTrace(CheckSharedIndex);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks account navigation from compact and standalone Explorer windows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SharedOneDriveNavigation()
    {
        var trace = await SessionTrace(CheckCloudFolders);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks link, unlink and retarget notifications without changing any Windows account.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DynamicAccounts()
    {
        var trace = await SessionTrace(CheckDynamicAccounts);
        await Assert.That(trace).IsEqualTo("True|North|North|True|True|True|South|True");
    }

    /// <summary>Exercises known location and tab labels without browsing personal folders.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LocationsAndDriveLabels()
    {
        const string Root = @"C:\";
        await Assert.That(ExplorerLayout.Caption(Root)).IsEqualTo(Root);
        await Assert.That(ExplorerLayout.Caption(Path.Combine(Root, "Leaf"))).IsEqualTo("Leaf");
        foreach (var part in new[] { FilePart.Home, FilePart.Desktop, FilePart.Documents, FilePart.Downloads, FilePart.Pictures, FilePart.Music, FilePart.Videos })
        {
            await Assert.That(Path.IsPathFullyQualified(ExplorerLayout.Location(part))).IsTrue();
        }
    }

    /// <summary>Routes Properties through the actual standalone and compact selection paths.</summary>
    /// <returns>Recorded assertions on the private desktop.</returns>
    private static List<string> CheckProperties()
    {
        const int Repeat = 1 << 30;
        const uint SystemDown = 0x104;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var key = new NativeMessage { Window = list, Message = SystemDown, Word = SubmitKey };
        var requests = fixture.PropertyRequests;
        var trace = new List<string>();
        browser.Activate(FilePart.Properties);
        trace.Add((requests[0] == (browser.Window, fixture.Child)).ToString());
        SelectBrowserRow(browser, 1);
        fixture.FailLaunch = true;
        trace.Add(host.RouteKey(key, out _).ToString());
        trace.Add((requests[1] == (browser.Window, fixture.File)).ToString());
        trace.Add(host.RouteKey(key with { Data = Repeat }, out _).ToString());
        trace.Add((!browser.Key(key with { Window = GetDlgItem(browser.Window, BrowserSearch) })).ToString());
        browser.Visit(fixture.Child);
        browser.Activate(FilePart.Properties);
        trace.Add((requests.Count == InitialFileCount && fixture.Launches.Count == 0).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.Select(1);
        host.FileToolbar(Desktop.FilesButton);
        fixture.ChooseAction("properties");
        trace.Add((requests[^1] == (host.Bar, fixture.File) && fixture.Model.State.Page == ShellPage.Notifications).ToString());
        fixture.FailLaunch = false;
        fixture.Open(InitialFileCount);
        fixture.Model.State.Select(0);
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("properties");
        trace.Add((requests[^1] == (host.Bar, fixture.Child) && !fixture.Model.State.IsOpen).ToString());
        trace.Add((ShellLaunch.Properties(host.Bar, Path.Combine(fixture.Data, "missing-no-ui.txt")) == 0).ToString());
        return trace;
    }

    /// <summary>Checks independent navigation and clean disposal.</summary>
    /// <returns>Observed outcomes.</returns>
    private static List<string> CheckIndependent()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        using var first = host.OpenExplorer(fixture.Data);
        using var second = host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, 0);
        var trace = new List<string> { (first.Window != second.Window && fixture.Model.State.Page == ShellPage.Files).ToString() };
        first.Publish(-1, new("stale"));
        first.Activate(FilePart.Back);
        first.Activate(FilePart.Forward);
        first.Activate(FilePart.NewTab);
        first.Visit(fixture.Child);
        first.Activate(FilePart.Tab1);
        trace.Add((first.Directory == fixture.Data && second.Directory == fixture.Child).ToString());
        first.Activate(FilePart.Tab2);
        first.Activate(FilePart.CloseTab);
        first.Visit(fixture.Child);
        first.Activate(FilePart.Back);
        first.Activate(FilePart.Forward);
        trace.Add((first.Directory == fixture.Child).ToString());
        first.Activate(FilePart.Up);
        WaitBrowser(fixture, first, InitialFileCount);
        _ = SendMessage(host.Panel, Desktop.IconsMessage, 0, 0);
        ExerciseBrowserFrame(first);
        ExerciseBrowserKeys(fixture, first);
        trace.Add((second.Directory == fixture.Child).ToString());
        fixture.ControlDown = true;
        _ = second.Key(new() { Window = second.Window, Message = 0x100, Word = 'W' });
        fixture.ControlDown = false;
        second.Publish(0, new("closed"));
        trace.Add((IsWindowVisible(first.Window) != 0).ToString());
        fixture.FailFeed = true;
        try
        {
            _ = host.OpenExplorer(string.Empty);
        }
        catch (IOException)
        {
            trace.Add(true.ToString());
        }

        fixture.FailFeed = false;
        _ = SendMessage(host.Panel, CommandMessage, Desktop.ExplorerButton, 0);
        trace.Add((fixture.Model.State.Page == ShellPage.Closed).ToString());
        fixture.Open();
        fixture.ControlDown = true;
        trace.Add(host.RouteKey(new() { Window = fixture.List, Message = 0x100, Word = 'N' }, out _).ToString());
        _ = host.ProcessRequest(new(1, "browser", "files", ["window"]));
        return trace;
    }

    /// <summary>Cycles a filtered list while a second window stays in Details.</summary>
    /// <returns>Logical and scaled row heights, caption and list counts.</returns>
    private static unsafe List<string> TraceContentRows()
    {
        const int DefaultDpi = 96;
        const int ScaledDpi = 144;
        const int Width = 1400;
        const int Height = 800;
        const int Capacity = 64;
        const uint GetHeight = 0x1A1;
        const uint SelectedCount = 0x190;
        using var fixture = new FilesFixture();
        using var window = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, window, InitialFileCount);
        WaitBrowser(fixture, second, InitialFileCount);
        var bounds = new NativeRect { Right = Width, Bottom = Height };
        _ = window.Handle(0x2E0, DefaultDpi, (nint)(&bounds));
        _ = second.Handle(0x2E0, DefaultDpi, (nint)(&bounds));
        var list = GetDlgItem(window.Window, Desktop.FolderList);
        _ = SetWindowText(GetDlgItem(window.Window, BrowserSearch), ".txt");
        WaitBrowser(fixture, window, 1);
        _ = SendMessage(list, SetBrowserSelection, 1, 0);
        List<string> trace = [SendMessage(list, GetHeight, 0, 0).ToString()];
        window.Activate(FilePart.View);
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        window.Activate(FilePart.View);
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        char* buffer = stackalloc char[Capacity];
        var length = GetWindowText(GetDlgItem(window.Window, (int)FilePart.View), buffer, Capacity);
        trace.Add(new(buffer, 0, length));
        trace.Add(SendMessage(GetDlgItem(second.Window, Desktop.FolderList), GetHeight, 0, 0).ToString());
        _ = InvalidateRect(list, 0, 0);
        _ = UpdateWindow(list);
        _ = window.Handle(0x2E0, ScaledDpi, (nint)(&bounds));
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        _ = window.Handle(0x2E0, DefaultDpi, (nint)(&bounds));
        window.Activate(FilePart.View);
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        length = GetWindowText(GetDlgItem(window.Window, (int)FilePart.View), buffer, Capacity);
        trace.Add(new(buffer, 0, length));
        _ = InvalidateRect(list, 0, 0);
        _ = UpdateWindow(list);
        _ = window.Handle(0x2E0, ScaledDpi, (nint)(&bounds));
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        _ = window.Handle(0x2E0, DefaultDpi, (nint)(&bounds));
        window.Activate(FilePart.View);
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        length = GetWindowText(GetDlgItem(window.Window, (int)FilePart.View), buffer, Capacity);
        trace.Add(new(buffer, 0, length));
        _ = InvalidateRect(list, 0, 0);
        _ = UpdateWindow(list);
        _ = window.Handle(0x2E0, ScaledDpi, (nint)(&bounds));
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        window.Activate(FilePart.View);
        list = GetDlgItem(window.Window, Desktop.FolderList);
        trace.Add(SendMessage(list, GetHeight, 0, 0).ToString());
        trace.Add(SendMessage(list, FileCountMessage, 0, 0).ToString());
        trace.Add(SendMessage(list, SelectedCount, 0, 0).ToString());
        return trace;
    }

    /// <summary>Exercises scale, compact mode, sortable headings and native draw messages.</summary>
    /// <param name="window">Window on a private desktop.</param>
    private static unsafe void ExerciseBrowserFrame(Browser window)
    {
        const int Scale = 144;
        const int NarrowWidth = 920;
        const int NarrowHeight = 660;
        const int WideWidth = 1400;
        const int WideHeight = 800;
        const int DefaultDpi = 96;
        const int ShowHidden = 205;
        var rect = new NativeRect { Right = NarrowWidth, Bottom = NarrowHeight };
        _ = window.Handle(0x2E0, Scale, (nint)(&rect));
        _ = window.Handle(0x0014, 0, 0);
        _ = window.Handle(0x0133, 0, 0);
        _ = window.Handle(0x0134, 0, 0);
        window.Activate(FilePart.Details);
        window.Activate(FilePart.View);
        _ = UpdateWindow(window.Window);
        rect = new() { Right = WideWidth, Bottom = WideHeight };
        _ = window.Handle(0x2E0, DefaultDpi, (nint)(&rect));
        window.Activate(FilePart.Preview);
        _ = UpdateWindow(window.Window);
        window.Activate(FilePart.Details);
        _ = UpdateWindow(window.Window);
        _ = SendMessage(window.Window, CommandMessage, ShowHidden, 0);
        foreach (var part in new[] { FilePart.Name, FilePart.Name, FilePart.Size, FilePart.Modified, FilePart.Type })
        {
            _ = SendMessage(window.Window, CommandMessage, (nuint)part, 0);
        }

        window.Draw(new() { Id = Desktop.FolderList, Index = uint.MaxValue });
        window.Draw(new() { Id = (uint)FilePart.Refresh, State = 1 });
        window.Draw(new() { Id = (uint)FilePart.Address });
        _ = SendMessage(window.Window, CommandMessage, 0, 0);
        _ = SendMessage(window.Window, CommandMessage, (nuint)FilePart.End, 0);
        _ = SendMessage(window.Window, CommandMessage, 0xCC, 0);
    }

    /// <summary>Routes keys across the edit and list controls.</summary>
    /// <param name="fixture">Test host.</param>
    /// <param name="window">Browser under test.</param>
    private static void ExerciseBrowserKeys(FilesFixture fixture, Browser window)
    {
        var list = GetDlgItem(window.Window, Desktop.FolderList);
        var input = GetDlgItem(window.Window, BrowserSearch);
        var address = GetDlgItem(window.Window, LocationBox);
        bool Key(nint target, int key, uint message = 0x100) =>
            fixture.Host.RouteKey(new() { Window = target, Message = message, Word = (nuint)key }, out _);

        _ = Key(list, 'X', 0x101);
        _ = Key(window.Window, 'Z');
        _ = Key(fixture.Host.Panel, 'Z');
        fixture.ControlDown = true;
        foreach (var key in "FTWNLCXVZ")
        {
            _ = Key(list, key);
        }

        _ = Key(input, 'C');
        fixture.ControlDown = false;
        _ = SetWindowText(address, "relative");
        _ = Key(address, SubmitKey);
        window.Activate(FilePart.Address);
        _ = SetWindowText(address, fixture.Data);
        _ = Key(address, SubmitKey);
        foreach (var key in new[] { 0x25, 0x27, 0x26, 0x2A })
        {
            _ = Key(list, key, 0x104);
        }

        _ = Key(list, 0x72);
        _ = Key(list, 0x09);
        _ = Key(list, 0x74);
        _ = Key(list, 0x71);
        _ = Key(list, 0x1B);
        _ = Key(GetDlgItem(window.Window, (int)FilePart.Copy), SubmitKey);
        window.Activate(FilePart.Windows);
        window.Activate(FilePart.Computer);
        window.Activate(FilePart.Up);
        window.Activate(FilePart.Copy);
        window.Activate(FilePart.Windows);
    }

    /// <summary>Runs real operations only inside the disposable test folder.</summary>
    /// <returns>Observed outcomes.</returns>
    private static List<string> CheckBrowserCommands()
    {
        using var fixture = new FilesFixture();
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, 0);
        var list = GetDlgItem(first.Window, Desktop.FolderList);
        var search = GetDlgItem(first.Window, BrowserSearch);
        var trace = new List<string>();
        _ = SendMessage(second.Window, CommandMessage, 0x6A, 0);
        first.Activate(FilePart.Copy);
        second.Activate(FilePart.Paste);
        fixture.Complete();
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, 0);
        second.Activate(FilePart.Rename);
        _ = second.Key(new() { Window = GetDlgItem(second.Window, Desktop.FolderList), Message = 0x100, Word = SubmitKey });
        SelectBrowserRow(first, 1);
        _ = UpdateWindow(first.Window);
        _ = UpdateWindow(list);
        _ = first.Key(new() { Window = list, Message = 0x100, Word = SubmitKey });
        trace.Add((fixture.Launches.Count == 1).ToString());
        fixture.FailLaunch = true;
        _ = first.Key(new() { Window = search, Message = 0x100, Word = SubmitKey });
        trace.Add((fixture.Launches.Count == InitialFileCount).ToString());
        first.Activate(FilePart.Copy);
        second.Activate(FilePart.New);
        second.Activate(FilePart.Paste);
        second.Activate(FilePart.Paste);
        _ = second.Key(new() { Window = GetDlgItem(second.Window, LocationBox), Message = 0x100, Word = SubmitKey });
        fixture.Complete();
        var copy = Path.Combine(fixture.Child, Path.GetFileName(fixture.File));
        trace.Add(File.Exists(copy).ToString());
        WaitBrowser(fixture, second, 1);
        RenameBrowser(second, FilePart.Rename, RenamedFileName);
        fixture.Complete();
        trace.Add(File.Exists(Path.Combine(fixture.Child, RenamedFileName)).ToString());
        second.Activate(FilePart.Refresh);
        WaitBrowser(fixture, second, 1);
        second.Activate(FilePart.Cut);
        first.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add(File.Exists(Path.Combine(fixture.Data, RenamedFileName)).ToString());
        RenameBrowser(second, FilePart.New, CreatedFolderName);
        fixture.Complete();
        trace.Add(Directory.Exists(Path.Combine(fixture.Child, CreatedFolderName)).ToString());
        _ = SetWindowText(search, "A folder");
        WaitBrowser(fixture, first, 1);
        SelectBrowserRow(first, 0);
        _ = SendMessage(first.Window, CommandMessage, 0x200CA, 0);
        trace.Add((first.Directory == fixture.Child).ToString());
        fixture.Open();
        fixture.Model.State.SetQuery("/unavailable");
        fixture.Wait(0);
        return trace;
    }

    /// <summary>Checks a single index and watcher delivering to separate browser queries.</summary>
    /// <returns>Observed outcomes.</returns>
    private static List<string> CheckSharedIndex()
    {
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Combine(root.Path, "volume")).FullName;
        var source = Path.Combine(volume, "ReportOne.txt");
        File.WriteAllText(source, string.Empty);
        var cache = Path.Combine(root.Path, "cache");
        var catalog = new DriveCatalog(cache) { Roots = () => [volume], Serial = static _ => 1 };
        using var fixture = new FilesFixture(catalog);
        var host = fixture.Host;
        using var first = host.OpenExplorer(string.Empty);
        using var second = host.OpenExplorer(string.Empty);
        const string Term = "Report";
        _ = SetWindowText(GetDlgItem(first.Window, BrowserSearch), Term);
        var worker = host.DriveWorker;
        fixture.Open();
        fixture.Model.State.SetQuery($"/{Term}");
        _ = SetWindowText(GetDlgItem(second.Window, BrowserSearch), Term);
        WaitBrowser(fixture, first, 1);
        WaitBrowser(fixture, second, 1);
        var trace = new List<string> { ReferenceEquals(worker, host.DriveWorker).ToString() };
        var next = Path.Combine(volume, "ReportTwo.txt");
        File.WriteAllText(next, string.Empty);
        WaitBrowser(fixture, first, InitialFileCount);
        WaitBrowser(fixture, second, InitialFileCount);
        fixture.Wait(InitialFileCount);
        trace.Add((Directory.GetFiles(cache, "*.dbrx").Length == 1).ToString());
        _ = UpdateWindow(GetDlgItem(second.Window, Desktop.FolderList));
        _ = SendMessage(first.Window, 0x10, 0, 0);
        File.Delete(source);
        fixture.Wait(1);
        fixture.Model.State.Close();
        WaitBrowser(fixture, second, 1);
        var enter = new NativeMessage { Window = GetDlgItem(second.Window, BrowserSearch), Message = 0x100, Word = SubmitKey };
        _ = second.Key(enter);
        trace.Add((fixture.Launches.Count == 0).ToString());
        SelectBrowserRow(second, 0);
        _ = second.Key(enter);
        trace.Add(fixture.Launches.SequenceEqual([next]).ToString());
        second.Activate(FilePart.Drives);
        WaitBrowser(fixture, second, 1);
        second.RefreshIndex();
        host.DeviceChanged(0x8000);
        second.Visit(volume);
        second.RefreshIndex();
        WaitBrowser(fixture, second, 1);
        trace.Add((second.Directory == volume).ToString());
        catalog.Stop();
        trace.Add(SpinWait.SpinUntil(() => worker.IsCompletedSuccessfully, TimeSpan.FromSeconds(BrowserTimeout)).ToString());
        return trace;
    }

    /// <summary>Changes the synthetic account list while three views are open.</summary>
    /// <returns>Accessible shortcut names, navigation and discovery outcomes.</returns>
    private static unsafe List<string> CheckDynamicAccounts()
    {
        const uint SettingsChanged = 0x001A;
        const int WithAccount = 2;
        static string CloudCaption(Browser browser)
        {
            const int Capacity = 64;
            char* buffer = stackalloc char[Capacity];
            var length = GetWindowText(GetDlgItem(browser.Window, (int)FilePart.Cloud1), buffer, Capacity);
            return new(buffer, 0, length);
        }

        Tile[] current = [];
        var reads = 0;
        using var fixture = new FilesFixture(cloud: () =>
        {
            _ = Interlocked.Increment(ref reads);
            return Volatile.Read(ref current);
        });
        fixture.Open();
        using var first = fixture.Host.OpenExplorer(string.Empty);
        using var second = fixture.Host.OpenExplorer(string.Empty);
        WaitBrowser(fixture, first, 1);
        WaitBrowser(fixture, second, 1);
        var trace = new List<string> { (GetDlgItem(first.Window, (int)FilePart.Cloud1) == 0).ToString() };
        var before = Volatile.Read(ref reads);
        Volatile.Write(ref current, [new("North", BrowseLocation, fixture.Data)]);
        first.Activate(FilePart.Refresh);
        WaitBrowser(fixture, first, WithAccount);
        WaitBrowser(fixture, second, WithAccount);
        fixture.Wait(WithAccount);
        trace.Add(CloudCaption(first));
        trace.Add(CloudCaption(second));
        trace.Add((Volatile.Read(ref reads) == before + 1).ToString());

        Volatile.Write(ref current, []);
        _ = SendMessage(fixture.Host.Bar, SettingsChanged, 0, 0);
        WaitBrowser(fixture, first, 1);
        WaitBrowser(fixture, second, 1);
        fixture.Wait(1);
        trace.Add((CloudCaption(second).Length == 0).ToString());
        second.Activate(FilePart.Cloud1);
        trace.Add((second.Directory.Length == 0).ToString());

        Volatile.Write(ref current, [new("South", BrowseLocation, fixture.Child)]);
        fixture.Host.FileCommand("refresh");
        fixture.Wait(WithAccount);
        WaitBrowser(fixture, first, WithAccount);
        WaitBrowser(fixture, second, WithAccount);
        trace.Add(CloudCaption(second));
        second.Activate(FilePart.Cloud1);
        WaitBrowser(fixture, second, 0);
        trace.Add((second.Directory == fixture.Child).ToString());
        return trace;
    }

    /// <summary>Exercises two synthetic OneDrive accounts on one isolated desktop.</summary>
    /// <returns>Navigation and discovery results.</returns>
    private static List<string> CheckCloudFolders()
    {
        const int PlacesAndDrive = 3;
        using var root = new SessionRoot();
        var personal = Directory.CreateDirectory(Path.Combine(root.Path, "OneDrive")).FullName;
        var work = Directory.CreateDirectory(Path.Combine(root.Path, "OneDrive - Work")).FullName;
        var thread = Environment.CurrentManagedThreadId;
        var background = false;
        using var fixture = new FilesFixture(cloud: () =>
        {
            background = thread != Environment.CurrentManagedThreadId;
            return [new(Path.GetFileName(personal), BrowseLocation, personal), new(Path.GetFileName(work), BrowseLocation, work)];
        });
        fixture.Open(PlacesAndDrive);
        fixture.Model.State.SetQuery("Work");
        fixture.Wait(1);
        fixture.Choose(0);
        fixture.Wait(0);
        var trace = new List<string> { background.ToString() };
        using var window = fixture.Host.OpenExplorer(string.Empty);
        WaitBrowser(fixture, window, PlacesAndDrive);
        fixture.ControlDown = true;
        fixture.ShiftDown = true;
        var list = GetDlgItem(window.Window, Desktop.FolderList);
        _ = window.Key(new() { Window = list, Message = 0x100, Word = '7' });
        _ = InvalidateRect(list, 0, 0);
        _ = UpdateWindow(list);
        fixture.ControlDown = false;
        fixture.ShiftDown = false;
        window.Activate(FilePart.Cloud4);
        trace.Add((window.Directory.Length == 0).ToString());
        window.Activate(FilePart.Cloud1);
        WaitBrowser(fixture, window, 0);
        trace.Add((window.Directory == personal).ToString());
        window.Activate(FilePart.Cloud2);
        WaitBrowser(fixture, window, 0);
        File.WriteAllText(Path.Combine(work, "Synced.txt"), string.Empty);
        WaitBrowser(fixture, window, 1);
        fixture.Wait(1);
        fixture.Host.FileToolbar(Desktop.ViewButton);
        fixture.Host.FileCommand("refresh");
        fixture.Wait(1);
        fixture.Host.Navigate(work);
        fixture.Wait(1);
        trace.Add((window.Directory == work).ToString());
        return trace;
    }

    /// <summary>Waits for a specific virtual row count.</summary>
    /// <param name="fixture">Private desktop.</param>
    /// <param name="window">Explorer.</param>
    /// <param name="count">Expected rows.</param>
    /// <exception cref="TimeoutException">The requested rows never arrived.</exception>
    private static void WaitBrowser(FilesFixture fixture, Browser window, int count)
    {
        var list = GetDlgItem(window.Window, Desktop.FolderList);
        if (!SpinWait.SpinUntil(
            () =>
        {
            fixture.Host.Drain();
            return window.Ready && (int)SendMessage(list, FileCountMessage, 0, 0) == count;
        },
            TimeSpan.FromSeconds(BrowserTimeout)))
        {
            throw new TimeoutException($"Expected {count} file rows in {window.Directory}.");
        }

        _ = UpdateWindow(window.Window);
        _ = UpdateWindow(list);
    }

    /// <summary>Stages a filtered selection and pastes into the compact browser.</summary>
    /// <returns>Selection, isolation and data observations.</returns>
    private static List<string> CheckBatchSelection()
    {
        const int AllRows = 3;
        const int Oversize = 1025;
        const uint SetCount = 0x1A7;
        const uint SelectedCount = 0x190;
        using var fixture = new FilesFixture();
        var other = Path.Combine(fixture.Data, "Zulu.txt");
        File.WriteAllText(other, BatchContents);
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        var destination = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(fixture.Data), "Mixed")).FullName;
        using var second = fixture.Host.OpenExplorer(destination);
        WaitBrowser(fixture, first, AllRows);
        WaitBrowser(fixture, second, 0);
        var list = GetDlgItem(first.Window, Desktop.FolderList);
        var trace = new List<string>();
        fixture.ControlDown = true;
        void SelectAll() => _ = first.Key(new() { Window = list, Message = 0x100, Word = 'A' });

        SelectBrowserRow(first, 1);
        first.Activate(FilePart.Copy);
        fixture.ShiftDown = true;
        SelectAll();
        var cleared = SendMessage(list, SelectedCount, 0, 0) == 0;
        fixture.ShiftDown = false;
        SelectAll();
        trace.Add((cleared && SendMessage(list, SelectedCount, 0, 0) == AllRows).ToString());
        trace.Add(VerifyMixedProperties(fixture, first).ToString());
        first.Activate(FilePart.Copy);
        second.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add((Directory.Exists(Path.Join(destination, Path.GetFileName(fixture.Child))) && File.Exists(Path.Join(destination, Path.GetFileName(other)))).ToString());
        WaitBrowser(fixture, first, AllRows);
        var previous = fixture.Host.FileOperation;
        _ = SendMessage(list, SetCount, Oversize, 0);
        SelectAll();
        first.Activate(FilePart.Properties);
        first.Activate(FilePart.Copy);
        _ = SendMessage(list, SetCount, AllRows + 1, 0);
        SelectAll();
        first.Activate(FilePart.Copy);
        _ = SendMessage(list, SetCount, AllRows, 0);
        SelectAll();
        first.Activate(FilePart.Refresh);
        first.Activate(FilePart.Cut);
        second.Activate(FilePart.Paste);
        trace.Add(ReferenceEquals(previous, fixture.Host.FileOperation).ToString());
        _ = SetWindowText(GetDlgItem(first.Window, BrowserSearch), ".txt");
        WaitBrowser(fixture, first, InitialFileCount);
        SelectAll();
        first.Activate(FilePart.Copy);
        first.Activate(FilePart.Refresh);
        WaitBrowser(fixture, first, InitialFileCount);
        trace.Add((SendMessage(list, SelectedCount, 0, 0) == InitialFileCount).ToString());
        PasteAfterEarlierMove(fixture);
        trace.Add(File.Exists(Path.Combine(fixture.Child, Path.GetFileName(fixture.File))).ToString());
        trace.Add((File.ReadAllText(Path.Combine(fixture.Child, Path.GetFileName(other))) == BatchContents).ToString());
        trace.Add((File.Exists(other) && File.Exists(fixture.File)).ToString());
        return trace;
    }

    /// <summary>Finishes an unrelated move before pasting a newer selection in the launcher.</summary>
    /// <param name="fixture">Private file browser desktop.</param>
    private static void PasteAfterEarlierMove(FilesFixture fixture)
    {
        var earlier = Path.Combine(fixture.Data, "Earlier.tmp");
        File.WriteAllText(earlier, string.Empty);
        fixture.Host.PerformFileOperation("move", [earlier], fixture.Child, string.Empty, CancellationToken.None);
        fixture.Host.Drain();
        fixture.Open();
        fixture.Host.Navigate(fixture.Child);
        fixture.Wait(1);
        fixture.Host.FileToolbar(Desktop.FilesButton);
        fixture.Host.FileCommand("paste");
        fixture.Complete();
    }

    /// <summary>Checks a second destination after a partial batch.</summary>
    /// <param name="move">Whether to cut the selection.</param>
    /// <returns>Results of transferring two files with a collision on the second.</returns>
    private static List<string> CheckBatchConflict(bool move)
    {
        const int LastRow = 2;
        const int TotalRows = 3;
        using var fixture = new FilesFixture();
        var source = Path.Combine(fixture.Data, "Zulu.txt");
        var conflict = Path.Combine(fixture.Child, Path.GetFileName(source));
        File.WriteAllText(source, BatchContents);
        File.WriteAllText(conflict, RenamedFileName);
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, TotalRows);
        WaitBrowser(fixture, second, 1);
        SelectBrowserRow(first, 1);
        _ = SendMessage(GetDlgItem(first.Window, Desktop.FolderList), SetBrowserSelection, 1, LastRow);
        _ = SendMessage(first.Window, CommandMessage, 0x100CA, 0);
        first.Activate(move ? FilePart.Cut : FilePart.Copy);
        second.Activate(FilePart.Paste);
        fixture.Complete();
        var trace = new List<string> { (File.Exists(fixture.File) != move && File.Exists(source) && File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File)))).ToString() };
        trace.Add((File.ReadAllText(conflict) == RenamedFileName).ToString());
        trace.Add((fixture.Model.Alerts.Count == 1).ToString());
        var retry = Directory.CreateDirectory(Path.Combine(fixture.Child, CreatedFolderName)).FullName;
        using var third = fixture.Host.OpenExplorer(retry);
        WaitBrowser(fixture, third, 0);
        third.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add((File.Exists(source) != move && File.Exists(Path.Combine(retry, Path.GetFileName(source))) && !File.Exists(Path.Join(retry, Path.GetFileName(fixture.File)))).ToString());
        trace.Add((fixture.Model.Alerts.Count == 1).ToString());
        return trace;
    }

    /// <summary>Selects a virtual file row.</summary>
    /// <param name="window">Browser.</param>
    /// <param name="index">Row offset.</param>
    private static void SelectBrowserRow(Browser window, int index)
    {
        var list = GetDlgItem(window.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, index);
        _ = SendMessage(window.Window, CommandMessage, 0x100CA, 0);
    }

    /// <summary>Enters a create or rename command.</summary>
    /// <param name="window">Explorer.</param>
    /// <param name="command">File action.</param>
    /// <param name="name">New name.</param>
    private static void RenameBrowser(Browser window, FilePart command, string name)
    {
        window.Activate(command);
        var box = GetDlgItem(window.Window, LocationBox);
        _ = SetWindowText(box, name);
        _ = window.Key(new() { Window = box, Message = 0x100, Word = SubmitKey });
    }
}
