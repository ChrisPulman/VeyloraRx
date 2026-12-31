// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks explicit external copies using isolated shell windows and simulated clipboard paths.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks keyboard ownership and private move preservation.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserImportsFiles()
    {
        var trace = await SessionTrace(ImportBrowserSelection);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Checks menu, shortcuts and compact destination readiness.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CompactImportsFiles()
    {
        var trace = await SessionTrace(ImportCompactSelection);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Exercises pending destinations, repeats and a staged cut on native controls.</summary>
    /// <returns>Observed effects.</returns>
    private static List<string> ImportBrowserSelection()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        using var source = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, source, InitialFileCount);
        using var target = host.OpenExplorer(fixture.Child);
        target.Activate(FilePart.Paste);
        var trace = new List<string> { (fixture.FileReads.Count == 0).ToString() };
        WaitBrowser(fixture, target, 0);
        var key = new NativeMessage { Window = GetDlgItem(target.Window, Desktop.FolderList), Message = 0x100, Word = 'V' };
        trace.Add((target.Key(key with { Data = Repeat }) && fixture.FileReads.Count == 0).ToString());
        fixture.WindowsDown = true;
        trace.Add((!target.Key(key)).ToString());
        fixture.WindowsDown = false;
        trace.Add((target.Key(key) && fixture.FileReads.Count == 1).ToString());
        SelectBrowserRow(source, 1);
        source.Activate(FilePart.Cut);
        var other = Path.Join(fixture.Data, "Résumé.txt");
        File.WriteAllText(other, BatchContents);
        fixture.ClipboardPaths.Clear();
        fixture.ClipboardPaths.Add(other);
        fixture.ShiftDown = true;
        trace.Add((target.Key(key) && fixture.FileReads[^1] == target.Window).ToString());
        fixture.Complete();
        trace.Add((File.Exists(other) && File.ReadAllText(Path.Join(fixture.Child, Path.GetFileName(other))) == BatchContents).ToString());
        fixture.ShiftDown = false;
        target.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add((!File.Exists(fixture.File) && File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File)))).ToString());
        return trace;
    }

    /// <summary>Checks that only explicit commands ever read the clipboard.</summary>
    /// <returns>Observed effects.</returns>
    private static List<string> ImportCompactSelection()
    {
        const string Import = "paste-windows";
        const int MenuIndex = 3;
        using var fixture = new FilesFixture { ControlDown = true };
        var host = fixture.Host;
        fixture.Open();
        host.FileCommand(Import);
        host.Navigate(fixture.Child);
        host.FileCommand(Import);
        fixture.Wait(0);
        var trace = new List<string> { (fixture.FileReads.Count == 0).ToString() };
        trace.Add((CompactKey(fixture, 'V') && fixture.Model.Alerts.Count == 1).ToString());
        fixture.ClipboardPaths.Add(fixture.File);
        host.FileToolbar(Desktop.FilesButton);
        fixture.Choose(MenuIndex);
        host.FileCommand(Import);
        fixture.Complete();
        fixture.Wait(1);
        trace.Add((fixture.FileReads.Count == InitialFileCount && fixture.FileReads[^1] == host.Panel).ToString());
        trace.Add(File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File))).ToString());
        _ = CompactKey(fixture, 'C');
        var other = Path.Join(fixture.Data, "Other.txt");
        File.WriteAllText(other, BatchContents);
        fixture.ClipboardPaths.Clear();
        fixture.ClipboardPaths.Add(other);
        fixture.ShiftDown = true;
        trace.Add(CompactKey(fixture, 'V').ToString());
        fixture.Complete();
        trace.Add((File.Exists(other) && File.Exists(Path.Join(fixture.Child, Path.GetFileName(other)))).ToString());
        return trace;
    }
}
