// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises archive creation through the compact and standalone file controls.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Captures zero, one or multiple selected entries before asking for the archive name.</summary>
    /// <param name="compact">Whether to use the launcher Files panel.</param>
    /// <param name="selected">Number of source entries.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(false, 1)]
    [Arguments(false, 2)]
    [Arguments(true, 0)]
    [Arguments(true, 1)]
    [Arguments(true, 2)]
    public async Task CreateZipDocuments(bool compact, int selected)
    {
        var trace = await SessionTrace(() => CheckZipDocuments(compact, selected));
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Rejects pending and oversized standalone selections before entering an archive name.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ZipSelectionBoundaries()
    {
        var trace = await SessionTrace(CheckZipSelectionBoundaries);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Reads actual archives created inside one fixture and verifies source preservation.</summary>
    /// <param name="compact">Selected file surface.</param>
    /// <param name="selected">Number of captured sources.</param>
    /// <returns>Archive and input observations.</returns>
    private static List<string> CheckZipDocuments(bool compact, int selected)
    {
        const string ArchiveName = "Selected files.ZIP";
        const string Contents = "isolated data";
        using var fixture = new FilesFixture();
        var directory = selected == 0 ? fixture.Child : fixture.Data;
        if (compact)
        {
            fixture.Open();
            fixture.Host.Navigate(directory);
            fixture.Wait(selected == 0 ? 0 : InitialFileCount);
            SelectZipSources(fixture.List, selected);
            fixture.Model.State.Select(selected == 1 ? 1 : 0);
            _ = SendMessage(fixture.Host.Panel, CommandMessage, FilesChanged, 0);
            fixture.Host.FileToolbar(Desktop.FilesButton);
            fixture.Host.FileCommand("zip");
            fixture.Model.State.SetQuery(ArchiveName);
            fixture.Choose(0);
            fixture.Complete();
        }
        else
        {
            using var browser = fixture.Host.OpenExplorer(directory);
            WaitBrowser(fixture, browser, selected == 0 ? 0 : InitialFileCount);
            SelectZipSources(GetDlgItem(browser.Window, Desktop.FolderList), selected);
            RenameBrowser(browser, FilePart.Zip, ArchiveName);
            fixture.Complete();
        }

        using var archive = ZipFile.OpenRead(Path.Join(directory, ArchiveName));
        var trace = new List<string> { (archive.Entries.Count == selected).ToString() };
        var file = archive.GetEntry(Path.GetFileName(fixture.File));
        var expected = selected == 0 ? file is null : file is not null && ReadZipText(file) == Contents;
        trace.Add(expected.ToString());
        trace.Add((File.ReadAllText(fixture.File) == Contents && Directory.Exists(fixture.Child)).ToString());
        return trace;
    }

    /// <summary>Sets only fixture list selections, including a mixed file and folder batch.</summary>
    /// <param name="list">File list handle.</param>
    /// <param name="selected">Number of rows to select.</param>
    private static void SelectZipSources(nint list, int selected)
    {
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        if (selected > 0)
        {
            _ = SendMessage(list, SetBrowserSelection, 1, 1);
        }

        if (selected == InitialFileCount)
        {
            _ = SendMessage(list, SetBrowserSelection, 1, 0);
        }
    }

    /// <summary>Reads a small synthetic archive entry.</summary>
    /// <param name="entry">Fixture entry.</param>
    /// <returns>The decompressed text.</returns>
    private static string ReadZipText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    /// <summary>Checks selection rejection through native controls without starting archive IO.</summary>
    /// <returns>Focus and operation observations.</returns>
    private static List<string> CheckZipSelectionBoundaries()
    {
        const uint SetCount = 0x1A7;
        const int Excess = 1025;
        using var fixture = new FilesFixture();
        using var browser = fixture.Host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        var address = GetDlgItem(browser.Window, LocationBox);
        fixture.Host.PerformFileOperation("zip", [fixture.File, fixture.Child], fixture.Data, "../invalid", CancellationToken.None);
        fixture.Host.Drain();
        var operation = fixture.Host.FileOperation;
        _ = SendMessage(list, SetCount, Excess, 0);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        _ = SetFocus(list);
        browser.Activate(FilePart.Zip);
        var trace = new List<string> { (GetFocus() != address).ToString() };
        browser.Visit(fixture.Child);
        browser.Activate(FilePart.Zip);
        trace.Add((GetFocus() != address).ToString());
        trace.Add((ReferenceEquals(operation, fixture.Host.FileOperation) && fixture.Model.Alerts.Count == 1).ToString());
        return trace;
    }
}
