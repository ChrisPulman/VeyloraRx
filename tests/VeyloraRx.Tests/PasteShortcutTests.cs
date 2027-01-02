// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises shortcut paste through the native folder menus.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks sibling creation for a mixed file and folder selection.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ShortcutSelectionCreatesEachSibling()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            using var browser = fixture.Host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            _ = SendMessage(list, SetBrowserSelection, 1, -1);
            fixture.Popup = static (_, _, _, _) => Desktop.CreateShortcut;
            _ = SendMessage(browser.Window, Desktop.FileContextMessage, (nuint)list, -1);
            fixture.Complete();
            return new List<string>
            {
                ValidLink(File.ReadAllBytes(ShortcutIn(fixture.Data, fixture.Child))).ToString(),
                ValidLink(File.ReadAllBytes(ShortcutIn(fixture.Data, fixture.File))).ToString(),
            };
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Imports both files and folders from the file clipboard.</summary>
    /// <param name="compact">Whether to use the compact surface.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PasteShortcutUsesFileClipboard(bool compact)
    {
        var trace = await SessionTrace(() => TraceClipboardShortcuts(compact));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Gives a private cut priority and leaves it available for a subsequent move.</summary>
    /// <param name="compact">Whether to use the compact surface.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PasteShortcutPreservesStagedCut(bool compact)
    {
        var trace = await SessionTrace(() => TraceStagedShortcut(compact));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks empty and populated clipboard requests on a real native menu.</summary>
    /// <param name="compact">Whether to use the compact surface.</param>
    /// <returns>Observed clipboard and filesystem behavior.</returns>
    private static List<string> TraceClipboardShortcuts(bool compact)
    {
        const string DestinationName = "Shortcut destination";
        const uint Disabled = 3;
        const int MarkerCount = 1;
        const int TwoReads = 2;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var destination = Path.Combine(Path.GetDirectoryName(fixture.Data)!, DestinationName);
        _ = Directory.CreateDirectory(destination);
        var marker = Path.Combine(destination, "marker.txt");
        File.WriteAllText(marker, BatchContents);
        using var browser = compact ? null : host.OpenExplorer(destination);
        if (compact)
        {
            fixture.Open();
            host.Navigate(destination);
            fixture.Wait(MarkerCount, marker);
        }
        else
        {
            WaitBrowser(fixture, browser!, MarkerCount);
        }

        var owner = compact ? host.Panel : browser!.Window;
        var list = compact ? fixture.List : GetDlgItem(owner, Desktop.FolderList);
        var trace = new List<string>();
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add(((GetMenuState(menu, Desktop.PasteShortcut, 0) & Disabled) == 0).ToString());
            return Desktop.PasteShortcut;
        };
        var previous = host.FileOperation;
        _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((ReferenceEquals(previous, host.FileOperation) && fixture.Model.Alerts.Count == 1).ToString());
        fixture.ClipboardPaths.Add(fixture.Child);
        fixture.ClipboardPaths.Add(fixture.File);
        fixture.Popup = static (_, _, _, _) => Desktop.PasteShortcut;
        _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((!ReferenceEquals(previous, host.FileOperation)).ToString());
        fixture.Complete();
        var folderLink = ShortcutIn(destination, fixture.Child);
        var fileLink = ShortcutIn(destination, fixture.File);
        trace.Add((File.Exists(folderLink) && ValidLink(File.ReadAllBytes(folderLink))).ToString());
        trace.Add((File.Exists(fileLink) && ValidLink(File.ReadAllBytes(fileLink))).ToString());
        trace.Add((Directory.Exists(fixture.Child) && File.Exists(fixture.File)).ToString());
        trace.Add((fixture.FileReads.Count == TwoReads && fixture.FileReads[^1] == owner).ToString());
        return trace;
    }

    /// <summary>Verifies shortcut paste does not consume or move a privately staged cut.</summary>
    /// <param name="compact">Whether to use the compact surface.</param>
    /// <returns>Observed routing and filesystem behavior.</returns>
    private static List<string> TraceStagedShortcut(bool compact)
    {
        const string OtherName = "Clipboard only.txt";
        const int FileRow = 1;
        const int DestinationCount = 1;
        const int ShortcutCount = 2;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        using var source = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, source, InitialFileCount);
        SelectBrowserRow(source, FileRow);
        source.Activate(FilePart.Cut);
        var other = Path.Combine(fixture.Child, OtherName);
        File.WriteAllText(other, BatchContents);
        fixture.ClipboardPaths.Add(other);
        using var browser = compact ? null : host.OpenExplorer(fixture.Child);
        if (compact)
        {
            fixture.Open();
            host.Navigate(fixture.Child);
            fixture.Wait(DestinationCount, other);
        }
        else
        {
            WaitBrowser(fixture, browser!, DestinationCount);
        }

        var owner = compact ? host.Panel : browser!.Window;
        var list = compact ? fixture.List : GetDlgItem(owner, Desktop.FolderList);
        fixture.Popup = static (_, _, _, _) => Desktop.PasteShortcut;
        var previous = host.FileOperation;
        _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        var trace = new List<string> { (!ReferenceEquals(previous, host.FileOperation)).ToString() };
        fixture.Complete();
        var link = ShortcutIn(fixture.Child, fixture.File);
        trace.Add((File.Exists(link) && ValidLink(File.ReadAllBytes(link))).ToString());
        trace.Add((File.Exists(fixture.File) && File.Exists(other)).ToString());
        trace.Add((!File.Exists(ShortcutIn(fixture.Child, other)) && fixture.FileReads.Count == 0).ToString());
        if (compact)
        {
            fixture.Wait(ShortcutCount);
            host.FileCommand(PasteCommand);
        }
        else
        {
            WaitBrowser(fixture, browser!, ShortcutCount);
            WaitBrowser(fixture, browser!, DestinationCount + 1);
            browser!.Activate(FilePart.Paste);
        }

        fixture.Complete();
        RecordMovedCut(trace, fixture, link, other);
        return trace;
    }

    /// <summary>Verifies the subsequent move operated on the staged item.</summary>
    /// <param name="trace">Recorded checks.</param>
    /// <param name="fixture">Isolated file system.</param>
    /// <param name="link">Existing shortcut.</param>
    /// <param name="other">Unrelated clipboard item.</param>
    private static void RecordMovedCut(List<string> trace, FilesFixture fixture, string link, string other)
    {
        trace.Add((!File.Exists(fixture.File) && File.Exists(Path.Combine(fixture.Child, Path.GetFileName(fixture.File)))).ToString());
        trace.Add((File.Exists(link) && File.Exists(other) && fixture.FileReads.Count == 0).ToString());
    }

    /// <summary>Computes the shortcut path in a destination directory.</summary>
    /// <param name="destination">Folder receiving the shortcut.</param>
    /// <param name="source">Target path.</param>
    /// <returns>The expected shell-link path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string ShortcutIn(string destination, string source) => Path.Combine(destination, $"{Path.GetFileName(source)} - Shortcut.lnk");
}
