// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using VeyloraRx.Clipboard;
using static VeyloraRx.NativeMethods;
using Browser = VeyloraRx.Desktop.ExplorerWindow;

namespace VeyloraRx.Tests;

/// <summary>Exercises incoming shell file lists without dragging any user file.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks bounded native memory handling, offsets and termination.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DropBlockValidation()
    {
        const int Header = 20;
        const int MaximumBytes = 1_048_576;
        var block = new byte[Header + sizeof(char)];
        await Assert.That(ClipboardText.ReadDrop(0)).IsEmpty();
        await Assert.That(ClipboardAccessor.ParseDrop(block.AsSpan(0, Header))).IsEmpty();
        await Assert.That(ClipboardAccessor.ParseDrop(new byte[MaximumBytes + 1])).IsEmpty();
        await Assert.That(ClipboardAccessor.ParseDrop(block)).IsEmpty();
        BinaryPrimitives.WriteInt32LittleEndian(block, block.Length);
        await Assert.That(ClipboardAccessor.ParseDrop(block)).IsEmpty();
        BinaryPrimitives.WriteInt32LittleEndian(block, Header);
        await Assert.That(ClipboardAccessor.ParseDrop(block)).IsEmpty();
        var ansi = new byte[Header + Encoding.ASCII.GetByteCount("C:\\One\0D:\\Two\0\0")];
        BinaryPrimitives.WriteInt32LittleEndian(ansi, Header);
        _ = Encoding.ASCII.GetBytes("C:\\One\0D:\\Two\0\0", ansi.AsSpan(Header));
        var paths = ClipboardAccessor.ParseDrop(ansi);
        await Assert.That(paths.Length).IsEqualTo(InitialFileCount);
        await Assert.That(paths[0]).IsEqualTo(@"C:\One");
        await Assert.That(paths[1]).IsEqualTo(@"D:\Two");
        await Assert.That(ClipboardAccessor.ParseDrop(ansi.AsSpan(0, ansi.Length - 1))).IsEmpty();
    }

    /// <summary>Checks real native drops, worker delivery, conflict handling and transfer isolation.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserFileDrops()
    {
        var trace = await SessionTrace(CopyDroppedItems);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Blocks stale, busy, invalid and oversized drops before any copy begins.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserRejectsInvalidDrops()
    {
        var trace = await SessionTrace(RejectDroppedItems);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Verifies physical row math beyond the packed ListBox hit-test limit.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DropRowBounds()
    {
        const int First = 70_000;
        const int Height = 30;
        const int CoordinateBits = 32;
        const int Width = 800;
        const int Bottom = 600;
        var client = new NativeRect { Right = Width, Bottom = Bottom };
        var second = (long)Height << CoordinateBits;
        await Assert.That(Browser.DropIndex(second, client, First, Height)).IsEqualTo(First + 1);
        await Assert.That(Browser.DropIndex(second - 1, client, First, Height)).IsEqualTo(-1);
        await Assert.That(Browser.DropIndex(Width, client, First, Height)).IsEqualTo(-1);
        await Assert.That(Browser.DropIndex((long)Bottom << CoordinateBits, client, First, Height)).IsEqualTo(-1);
        await Assert.That(Browser.DropIndex(0, client, -1, Height)).IsEqualTo(-1);
        await Assert.That(Browser.DropIndex(0, client, First, 0)).IsEqualTo(-1);
        var drives = new FolderView("Drives");
        await Assert.That(drives.DropDirectory(0)).IsEmpty();
    }

    /// <summary>Checks scrolled filtered child targets, file rows and nonclient drops.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BrowserSubfolderDrops()
    {
        var trace = await SessionTrace(DropOnChild);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Hits a folder that differs from the selection and unfiltered source index.</summary>
    /// <returns>Observations from a private desktop.</returns>
    private static List<string> DropOnChild()
    {
        const int FolderCount = 80;
        const int Scroll = 20;
        const uint SetTop = 0x197;
        const uint GetTop = 0x18E;
        const string Filter = "Group";
        using var fixture = new FilesFixture();
        var folders = new string[FolderCount];
        for (var index = 0; index < folders.Length; index++)
        {
            folders[index] = Directory.CreateDirectory(Path.Join(fixture.Data, $"Group {index:D2}")).FullName;
        }

        _ = Directory.CreateDirectory(Path.Join(fixture.Data, "Z last"));
        var host = fixture.Host;
        using var target = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, target, FolderCount + InitialFileCount + 1);
        var list = GetDlgItem(target.Window, Desktop.FolderList);
        var previous = host.FileOperation;
        SendDrop(target.Window, [fixture.File], RowPoint(target, 0), true);
        var trace = new List<string> { ReferenceEquals(previous, host.FileOperation).ToString() };
        _ = SetWindowText(GetDlgItem(target.Window, BrowserSearch), Filter);
        WaitBrowser(fixture, target, FolderCount);
        target.Activate(FilePart.Name);
        WaitBrowser(fixture, target, FolderCount);
        Array.Reverse(folders);
        target.Activate(FilePart.View);
        SelectBrowserRow(target, 0);
        _ = SendMessage(list, SetTop, Scroll, 0);
        var first = (int)SendMessage(list, GetTop, 0, 0);
        trace.Add((first > 0).ToString());
        var row = first + 1;
        SendDrop(target.Window, [fixture.File], RowPoint(target, row));
        fixture.Complete();
        var leaf = Path.GetFileName(fixture.File);
        trace.Add(File.Exists(Path.Join(folders[row], leaf)).ToString());
        trace.Add((!File.Exists(Path.Join(folders[first], leaf)) && !File.Exists(Path.Join(folders[0], leaf))).ToString());
        target.Visit(folders[row]);
        WaitBrowser(fixture, target, 1);
        var extra = Path.Join(fixture.Child, "Other.txt");
        File.WriteAllText(extra, BatchContents);
        SendDrop(target.Window, [extra], RowPoint(target, 0));
        fixture.Complete();
        trace.Add(File.Exists(Path.Join(folders[row], Path.GetFileName(extra))).ToString());
        trace.Add((fixture.Model.Alerts.Count == 0 && File.Exists(extra)).ToString());
        return trace;
    }

    /// <summary>Maps the actual rectangle of a native list row to the frame client area.</summary>
    /// <param name="browser">Receiving private frame.</param>
    /// <param name="row">Visible item index.</param>
    /// <returns>Physical point inside the row.</returns>
    private static unsafe long RowPoint(Browser browser, int row)
    {
        const uint ItemRectangle = 0x198;
        const int CoordinateBits = 32;
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        NativeRect bounds = default;
        _ = SendMessage(list, ItemRectangle, (nuint)row, (nint)(&bounds));
        var point = ((long)(bounds.Top + 1) << CoordinateBits) | (uint)(bounds.Left + 1);
        _ = MapWindowPoints(list, browser.Window, ref point, 1);
        return point;
    }

    /// <summary>Uses two receivers to verify the drop destination and independent paste selection.</summary>
    /// <returns>Observations from a private desktop.</returns>
    private static List<string> CopyDroppedItems()
    {
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        const string Leaf = "Résumé α.txt";
        var nested = Path.Join(fixture.Child, Leaf);
        File.WriteAllText(nested, BatchContents);
        var destination = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(fixture.Data), "Received")).FullName;
        using var source = host.OpenExplorer(fixture.Data);
        using var target = host.OpenExplorer(destination);
        WaitBrowser(fixture, source, InitialFileCount);
        WaitBrowser(fixture, target, 0);
        SelectBrowserRow(source, 1);
        source.Activate(FilePart.Copy);
        var registered = AcceptsDrops(target.Window);
        var previous = host.FileOperation;
        SendDrop(target.Window, [fixture.Child, fixture.File]);
        var active = host.FileOperation;
        var trace = new List<string> { (registered && !ReferenceEquals(previous, active)).ToString() };
        SendDrop(target.Window, [nested]);
        trace.Add(ReferenceEquals(active, host.FileOperation).ToString());
        fixture.Complete();
        WaitBrowser(fixture, target, InitialFileCount);
        var copied = Path.Join(destination, Path.GetFileName(fixture.File));
        trace.Add((File.Exists(fixture.File) && File.Exists(nested) && File.Exists(copied)).ToString());
        trace.Add((File.ReadAllText(Path.Join(destination, Path.GetFileName(fixture.Child), Leaf)) == BatchContents).ToString());
        trace.Add((!File.Exists(Path.Join(destination, Leaf)) && fixture.Model.Alerts.Count == 0).ToString());
        File.WriteAllText(copied, BatchContents);
        SendDrop(target.Window, [fixture.File]);
        fixture.Complete();
        trace.Add((File.ReadAllText(copied) == BatchContents && fixture.Model.Alerts.Count == 1).ToString());
        target.Visit(fixture.Child);
        WaitBrowser(fixture, target, 1);
        target.Activate(FilePart.Paste);
        fixture.Complete();
        trace.Add(File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File))).ToString());
        trace.Add((fixture.Launches.Count == 0).ToString());
        return trace;
    }

    /// <summary>Checks that no invalid batch schedules even a prefix of its paths.</summary>
    /// <returns>Observations from the private message thread.</returns>
    private static List<string> RejectDroppedItems()
    {
        const int Excess = 1025;
        const int OversizedCharacters = 524_288;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        using var browser = host.OpenExplorer(string.Empty);
        var previous = host.FileOperation;
        WaitBrowser(fixture, browser, 1);
        SendDrop(browser.Window, [fixture.File]);
        var trace = new List<string> { (!AcceptsDrops(browser.Window) && ReferenceEquals(previous, host.FileOperation)).ToString() };
        browser.Visit(fixture.Child);
        SendDrop(browser.Window, [fixture.File]);
        trace.Add((!AcceptsDrops(browser.Window) && ReferenceEquals(previous, host.FileOperation)).ToString());
        WaitBrowser(fixture, browser, 0);
        browser.Activate(FilePart.Address);
        SendDrop(browser.Window, [fixture.File]);
        trace.Add((!AcceptsDrops(browser.Window) && ReferenceEquals(previous, host.FileOperation)).ToString());
        _ = browser.Key(new() { Window = GetDlgItem(browser.Window, LocationBox), Message = 0x100, Word = 0x1B });
        SendDrop(browser.Window, [fixture.File, "relative.txt"]);
        SendDrop(browser.Window, [fixture.File, @"C:\"]);
        SendDrop(browser.Window, []);
        var batch = new string[Excess];
        Array.Fill(batch, fixture.File);
        SendDrop(browser.Window, batch);
        SendDrop(browser.Window, [new string('x', OversizedCharacters)]);
        trace.Add((AcceptsDrops(browser.Window) && ReferenceEquals(previous, host.FileOperation)).ToString());
        trace.Add((!File.Exists(Path.Join(fixture.Child, Path.GetFileName(fixture.File)))).ToString());
        return trace;
    }

    /// <summary>Checks the actual shell registration independently of message delivery.</summary>
    /// <param name="window">Private browser frame.</param>
    /// <returns>Whether the frame advertises file drops.</returns>
    private static bool AcceptsDrops(nint window)
    {
        const int ExtendedStyle = -20;
        const int AcceptFiles = 0x10;
        return (NativeMethods.GetWindowLong(window, ExtendedStyle) & AcceptFiles) != 0;
    }

    /// <summary>Reads the native file acceptance flag.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Reads a private frame's style bits.</summary>
        /// <param name="window">Browser frame.</param>
        /// <param name="index">Window attribute.</param>
        /// <returns>Selected style bits.</returns>
        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int GetWindowLong(nint window, int index);
    }
}
