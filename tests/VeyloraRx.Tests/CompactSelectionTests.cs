// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises extended file selection through the launcher's native list.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Reads selected rows independently of the caret.</summary>
    private const uint SelectedFileCount = 0x190;

    /// <summary>ListBox selection change for the compact list.</summary>
    private const nuint FilesChanged = 0x100CA;

    /// <summary>Checks the Actions menu captures all rows and preserves selection boundaries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompactBatchMenu()
    {
        var trace = await SessionTrace(ExerciseCompactMenu);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks list-only shortcuts, clearing, stale updates and moving two selected files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompactBatchKeys()
    {
        var trace = await SessionTrace(ExerciseCompactKeys);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Protects drive pickers and pending navigation from repeated or stale pastes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompactTransferBoundaries()
    {
        var trace = await SessionTrace(ExerciseCompactBoundaries);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Verifies complementary selection through the toolbar and keyboard on both file surfaces.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvertSelections()
    {
        var trace = await SessionTrace(ExerciseInversion);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks that a large virtual selection inverts without truncating indexes or allocating after warmup.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LargeSelectionInverts()
    {
        var trace = await SessionTrace(ExerciseLargeInversion);
        await Assert.That(trace).IsEqualTo("True|True|True|0");
    }

    /// <summary>Ensures inversion stays in the filtered list and respects modifiers and edit focus.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InversionRespectsFilter()
    {
        var trace = await SessionTrace(ExerciseFilteredInversion);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Exercises native list state, text controls and selection-dependent commands.</summary>
    /// <returns>Observations from the isolated desktop thread.</returns>
    private static List<string> ExerciseInversion()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'I' };
        var passed = !browser.Key(key with { Window = GetDlgItem(browser.Window, BrowserSearch) });
        foreach (var letter in "BDEGHJKMOPQRSUYZ")
        {
            passed &= !browser.Key(key with { Word = letter });
        }

        var trace = new List<string> { passed.ToString() };
        trace.Add(browser.Key(key).ToString());
        _ = browser.Key(key with { Data = Repeat });
        browser.Activate(FilePart.Properties);
        trace.Add((fixture.PropertyRequests[0].Path == fixture.File).ToString());
        _ = SendMessage(browser.Window, CommandMessage, (nuint)FilePart.Invert, 0);
        browser.Activate(FilePart.Properties);
        trace.Add((fixture.PropertyRequests[1].Path == fixture.Child).ToString());
        browser.Visit(fixture.Child);
        _ = browser.Key(key);
        WaitBrowser(fixture, browser, 0);
        _ = browser.Key(key);
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == 0).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        host.FileToolbar(Desktop.InvertButton);
        fixture.Wait(InitialFileCount);
        trace.Add(CompactKey(fixture, 'I').ToString());
        trace.Add((fixture.Model.State.SelectedIndex == 1).ToString());
        _ = SendMessage(host.Panel, CommandMessage, Desktop.InvertButton, 0);
        trace.Add((fixture.Model.State.SelectedIndex == 0).ToString());
        _ = CompactKey(fixture, 'A');
        _ = CompactKey(fixture, 'I');
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == 0).ToString());
        _ = CompactKey(fixture, 'I');
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == InitialFileCount).ToString());
        host.FileToolbar(Desktop.FilesButton);
        host.FileToolbar(Desktop.InvertButton);
        return trace;
    }

    /// <summary>Checks disjoint and contiguous ranges beyond the 16-bit boundary.</summary>
    /// <returns>Large-list observations.</returns>
    private static List<string> ExerciseLargeInversion()
    {
        const int High = 70_000;
        const int Total = 100_000;
        const int Marked = 3;
        const uint GetSelected = 0x187;
        const uint SetCount = 0x1A7;
        using var fixture = new FilesFixture();
        fixture.Open();
        var list = fixture.List;
        _ = SendMessage(list, SetCount, Total, 0);
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, 1);
        _ = SendMessage(list, SetBrowserSelection, 1, High);
        _ = SendMessage(list, SetBrowserSelection, 1, High + 1);
        fixture.Host.InvertFileSelection(list, Marked + 1);
        var trace = new List<string> { (SendMessage(list, SelectedFileCount, 0, 0) == Marked).ToString() };
        fixture.Host.InvertFileSelection(list, Marked);
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == Total - Marked && SendMessage(list, GetSelected, High, 0) == 0).ToString());
        fixture.Host.InvertFileSelection(list, Total - Marked);
        trace.Add((SendMessage(list, SelectedFileCount, 0, 0) == Marked && SendMessage(list, GetSelected, 1, 0) == 1 && SendMessage(list, GetSelected, High + 1, 0) == 1).ToString());
        var before = GC.GetAllocatedBytesForCurrentThread();
        fixture.Host.InvertFileSelection(list, Marked);
        fixture.Host.InvertFileSelection(list, Total - Marked);
        trace.Add((GC.GetAllocatedBytesForCurrentThread() - before).ToString(System.Globalization.CultureInfo.InvariantCulture));
        return trace;
    }

    /// <summary>Checks the complementary selection on a two-file projection of a larger directory.</summary>
    /// <returns>Observations from the isolated desktop thread.</returns>
    private static List<string> ExerciseFilteredInversion()
    {
        const int Repeat = 1 << 30;
        const string Filter = ".txt";
        using var fixture = new FilesFixture { ControlDown = true };
        File.WriteAllText(Path.Join(fixture.Data, "Zulu.txt"), BatchContents);
        var host = fixture.Host;
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, MovedFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SetWindowText(GetDlgItem(browser.Window, BrowserSearch), Filter);
        WaitBrowser(fixture, browser, InitialFileCount);
        var key = new NativeMessage { Window = list, Message = 0x100, Word = 'I' };
        fixture.ShiftDown = true;
        var matched = browser.Key(key) && browser.Key(key) && SendMessage(list, SelectedFileCount, 0, 0) == InitialFileCount;
        var trace = new List<string> { matched.ToString() };
        _ = SendMessage(list, SetBrowserSelection, 0, 1);
        fixture.ShiftDown = false;
        _ = browser.Key(key);
        browser.Activate(FilePart.Properties);
        trace.Add((fixture.PropertyRequests[0].Path == Path.Join(fixture.Data, "Zulu.txt")).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(MovedFileCount);
        fixture.Model.State.SetQuery(Filter);
        fixture.Wait(InitialFileCount);
        trace.Add((!host.RouteKey(key with { Window = GetDlgItem(host.Panel, BrowserSearch) }, out _)).ToString());
        fixture.ShiftDown = true;
        trace.Add((CompactKey(fixture, 'I') && SendMessage(fixture.List, SelectedFileCount, 0, 0) == InitialFileCount).ToString());
        _ = SendMessage(fixture.List, SetBrowserSelection, 0, 1);
        fixture.ShiftDown = false;
        key = key with { Window = fixture.List };
        trace.Add(host.RouteKey(key, out _).ToString());
        trace.Add(host.RouteKey(key with { Data = Repeat }, out _).ToString());
        trace.Add(host.RouteKey(key with { Message = 0x101 }, out _).ToString());
        trace.Add((fixture.Model.State.SelectedIndex == 1 && fixture.Model.State.Query == Filter).ToString());
        return trace;
    }

    /// <summary>Checks shortcut routing during a drive or folder transition.</summary>
    /// <returns>Whether unexpected work was refused.</returns>
    private static List<string> ExerciseCompactBoundaries()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var unassigned = true;
        foreach (var key in "0BDWZ")
        {
            unassigned &= !CompactKey(fixture, key);
        }

        var trace = new List<string> { unassigned.ToString() };
        var previous = host.FileOperation;
        _ = CompactKey(fixture, 'A');
        _ = CompactKey(fixture, 'C');
        trace.Add(host.RouteKey(new() { Window = fixture.List, Message = 0x100, Word = 'V', Data = Repeat }, out _).ToString());
        host.Navigate(string.Empty);
        _ = CompactKey(fixture, 'V');
        trace.Add(ReferenceEquals(previous, host.FileOperation).ToString());
        fixture.Wait(1);
        _ = CompactKey(fixture, 'V');
        trace.Add(ReferenceEquals(previous, host.FileOperation).ToString());
        host.Navigate(Path.Join(fixture.Data, "Unavailable"));
        fixture.Wait(1);
        _ = CompactKey(fixture, 'C');
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        _ = CompactKey(fixture, 'V');
        trace.Add(ReferenceEquals(previous, host.FileOperation).ToString());
        return trace;
    }

    /// <summary>Copies a mixed selection from the compact action menu into an independent window.</summary>
    /// <returns>Control observations.</returns>
    private static List<string> ExerciseCompactMenu()
    {
        const uint SetCount = 0x1A7;
        const int Excess = 1025;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        var destination = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(fixture.Data), "Received")).FullName;
        using var browser = host.OpenExplorer(destination);
        WaitBrowser(fixture, browser, 0);
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var trace = new List<string> { CompactKey(fixture, 'A').ToString() };
        _ = SendMessage(host.Panel, CommandMessage, Desktop.NextPageButton, 0);
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == InitialFileCount).ToString());
        host.AcceptSelection(0);
        trace.Add((fixture.Launches.Count == 0 && fixture.Count == InitialFileCount).ToString());
        host.FileToolbar(Desktop.FilesButton);
        trace.Add((!CompactKey(fixture, 'A')).ToString());
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        browser.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add((Directory.Exists(Path.Join(destination, Path.GetFileName(fixture.Child))) && File.Exists(Path.Join(destination, Path.GetFileName(fixture.File)))).ToString());
        _ = SendMessage(fixture.List, SetCount, Excess, 0);
        _ = CompactKey(fixture, 'A');
        host.FileToolbar(Desktop.FilesButton);
        var restricted = fixture.Count;
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        _ = CompactKey(fixture, 'A');
        _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
        host.FileToolbar(Desktop.FilesButton);

        // An empty selection permits creating an empty ZIP. An oversized selection cannot be archived.
        trace.Add((fixture.Count == restricted + 1).ToString());
        return trace;
    }

    /// <summary>Copies and moves selections under changing filters without touching the system clipboard.</summary>
    /// <returns>Control observations.</returns>
    private static List<string> ExerciseCompactKeys()
    {
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        var other = Path.Join(fixture.Data, "Other.txt");
        File.WriteAllText(other, BatchContents);
        File.WriteAllText(Path.Join(fixture.Child, "Existing.txt"), BatchContents);
        fixture.Open();
        var trace = new List<string> { CompactKey(fixture, 'C').ToString() };
        _ = CompactKey(fixture, 'V');
        host.Navigate(fixture.Data);
        fixture.Wait(MovedFileCount);
        trace.Add((!host.RouteKey(new() { Window = GetDlgItem(host.Panel, BrowserSearch), Message = 0x100, Word = 'A' }, out _)).ToString());
        _ = CompactKey(fixture, 'A');
        fixture.Model.State.SetQuery(".txt");
        fixture.Wait(InitialFileCount);
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == 0).ToString());
        fixture.ShiftDown = true;
        trace.Add(CompactKey(fixture, 'A').ToString());
        fixture.ShiftDown = false;
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, 1);
        _ = SendMessage(host.Panel, CommandMessage, FilesChanged, 0);
        _ = CompactKey(fixture, 'C');
        trace.Add((fixture.Model.State.SelectedIndex == 1).ToString());
        _ = CompactKey(fixture, 'A');
        _ = CompactKey(fixture, 'X');
        host.Navigate(fixture.Child);
        fixture.Wait(1);
        trace.Add(CompactKey(fixture, 'V').ToString());
        fixture.Complete();
        trace.Add((File.Exists(Path.Join(fixture.Child, Path.GetFileName(other))) && File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File)))).ToString());
        trace.Add((!File.Exists(fixture.File) && !File.Exists(other)).ToString());
        return trace;
    }

    /// <summary>Routes a key press and release to the compact file list.</summary>
    /// <param name="fixture">Isolated desktop.</param>
    /// <param name="key">Virtual key.</param>
    /// <returns>Whether the panel consumed the key.</returns>
    private static bool CompactKey(FilesFixture fixture, char key)
    {
        var input = new NativeMessage { Window = fixture.List, Message = 0x100, Word = key };
        var handled = fixture.Host.RouteKey(input, out _);
        _ = fixture.Host.RouteKey(input with { Message = 0x101 }, out _);
        return handled;
    }
}
