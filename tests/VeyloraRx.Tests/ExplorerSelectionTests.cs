// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

using static VeyloraRx.NativeMethods;
using Selection = VeyloraRx.Windows.ExplorerSelection;

namespace VeyloraRx.Tests;

/// <summary>Exercises the shell parser without launching interactive Explorer windows.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks physical item parsing, bounds, cancellation and cross-folder rejection.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ExplorerSelectionBounds()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        var child = Directory.CreateDirectory(Path.Join(root.Path, "Test, folder")).FullName;
        var file = Path.Join(root.Path, "A & B.txt");
        await File.WriteAllTextAsync(file, string.Empty, token);
        var nested = Path.Join(child, "Nested.txt");
        await File.WriteAllTextAsync(nested, string.Empty, token);
        var missing = Path.Join(child, "gone.txt");
        var called = 0;
        int Accept(nint folder, uint count, nint items, uint flags)
        {
            called++;
            return folder != 0 && flags == 0 && (count == 0 ? items == 0 : ValidChildren(items, count)) ? 0 : -1;
        }

        const int TooMany = 1025;
        const int Large = 33;
        await Assert.That(Selection.Open([], Accept, token)).IsFalse();
        await Assert.That(Selection.Open(new string[TooMany], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([Path.GetPathRoot(file)!], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([missing], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([file, "relative"], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([$"{file}\0extra"], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([file, missing], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([file, nested], Accept, token)).IsFalse();
        await Assert.That(Selection.Open([file], Accept, stop.Token)).IsFalse();
        await Assert.That(Selection.Open([file, child], Accept, stop.Token)).IsFalse();
        await Assert.That(called).IsEqualTo(0);
        await Assert.That(Selection.Open([file], Accept, token)).IsTrue();
        await Assert.That(Selection.Open([file, child], Accept, token)).IsTrue();
        var paths = new string[Large];
        Array.Fill(paths, file);
        await Assert.That(Selection.Open(paths, Accept, token)).IsTrue();
        const int Accepted = 3;
        await Assert.That(called).IsEqualTo(Accepted);
    }

    /// <summary>Exercises native list capture, bounded dispatch and UI-thread fallback.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ExplorerSelectionHandoff()
    {
        var trace = await SessionTrace(ExerciseExplorerHandoff);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Checks the multithreaded apartment for the combined sheet and propagates shell failures.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task BatchProperties()
    {
        var trace = await SessionTrace(CheckBatchProperties);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
        await Assert.That(Selection.ShowData(-1, 0, static (_, _) => 0)).IsEqualTo(-1);
        var accepted = await Task.Run(static () =>
        {
            using var apartment = new Windows.ShellApartment();
            string[] files = [Path.Combine(Environment.SystemDirectory, "kernel32.dll"), Path.Combine(Environment.SystemDirectory, "user32.dll")];
            return Selection.Properties(files, static (data, _) => data == 0 ? -1 : 0, CancellationToken.None);
        });
        await Assert.That(accepted).IsTrue();
    }

    /// <summary>Routes Alt+Enter and frozen compact selections through the native shell data object.</summary>
    /// <returns>Observed results.</returns>
    private static List<string> CheckBatchProperties()
    {
        using var fixture = new FilesFixture();
        using var release = new ManualResetEventSlim();
        var host = fixture.Host;
        var ui = Environment.CurrentManagedThreadId;
        var calls = 0;
        fixture.ShowBatch = (data, flags) =>
        {
            if (data != 0 && flags == 0 && Environment.CurrentManagedThreadId != ui)
            {
                _ = Interlocked.Increment(ref calls);
            }

            return release.Wait(TimeSpan.FromSeconds(BrowserTimeout)) ? 0 : -1;
        };
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        var trace = new List<string> { browser.Key(new() { Window = list, Message = 0x104, Word = SubmitKey }).ToString() };
        browser.Activate(FilePart.Properties);
        release.Set();
        FinishExplorer(fixture);
        trace.Add((Volatile.Read(ref calls) == 1 && fixture.PropertyRequests.Count == 0).ToString());
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, -1);
        _ = SendMessage(host.Panel, CommandMessage, FilesChanged, 0);
        host.FileToolbar(Desktop.FilesButton);
        fixture.ShowBatch = static (_, _) => -1;
        const int PropertiesFromEnd = 6;
        fixture.Choose(fixture.Count - PropertiesFromEnd);
        FinishExplorer(fixture);
        trace.Add((!fixture.Model.State.IsOpen).ToString());
        trace.Add((fixture.Model.Alerts.Count == 1).ToString());
        fixture.ShowBatch = static (_, _) => throw new InvalidOperationException("Shell error");
        browser.Activate(FilePart.Properties);
        FinishExplorer(fixture);
        trace.Add((fixture.Model.Alerts.Count == InitialFileCount && fixture.PropertyRequests.Count == 0 && fixture.Launches.Count == 0).ToString());
        return trace;
    }

    /// <summary>Requires a single data object for a mixed selection.</summary>
    /// <param name="fixture">Private desktop.</param>
    /// <param name="browser">Window with a mixed selection.</param>
    /// <returns>Whether the native batch was passed to the shell.</returns>
    private static bool VerifyMixedProperties(FilesFixture fixture, Desktop.ExplorerWindow browser)
    {
        var grouped = false;
        fixture.ShowBatch = (data, flags) =>
        {
            grouped = data != 0 && flags == 0;
            return 0;
        };
        browser.Activate(FilePart.Properties);
        FinishExplorer(fixture);
        return grouped && fixture.PropertyRequests.Count == 0;
    }

    /// <summary>Checks that each borrowed child is exactly one shell item and a terminator.</summary>
    /// <param name="items">Array of live PIDL pointers.</param>
    /// <param name="count">Number of pointers.</param>
    /// <returns>Whether all identifiers are relative children.</returns>
    private static bool ValidChildren(nint items, uint count)
    {
        for (var index = 0; index < count; index++)
        {
            var item = Marshal.ReadIntPtr(items, index * IntPtr.Size);
            var size = (ushort)Marshal.ReadInt16(item);
            if (size == 0 || Marshal.ReadInt16(item, size) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Exercises the real private desktop controls and substitutes only the final shell call.</summary>
    /// <returns>Dispatch observations.</returns>
    private static List<string> ExerciseExplorerHandoff()
    {
        using var fixture = new FilesFixture();
        using var release = new ManualResetEventSlim();
        var host = fixture.Host;
        var ui = Environment.CurrentManagedThreadId;
        var worker = false;
        uint received = 0;
        fixture.SelectItems = (_, count, _, _) =>
        {
            worker = ui != Environment.CurrentManagedThreadId;
            Volatile.Write(ref received, count);
            return release.Wait(TimeSpan.FromSeconds(BrowserTimeout)) ? 0 : -1;
        };
        using var browser = host.OpenExplorer(fixture.Data);
        WaitBrowser(fixture, browser, InitialFileCount);
        var list = GetDlgItem(browser.Window, Desktop.FolderList);
        _ = SendMessage(list, SetBrowserSelection, 1, -1);
        browser.Activate(FilePart.Windows);
        browser.Activate(FilePart.Windows);
        release.Set();
        FinishExplorer(fixture);
        var trace = new List<string>
        {
            worker.ToString(),
            (Volatile.Read(ref received) == InitialFileCount).ToString(),
            (fixture.Launches.Count == 1 && fixture.Launches[0] == fixture.Data).ToString(),
        };
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        browser.Activate(FilePart.Windows);
        fixture.Open();
        fixture.SelectItems = static (_, _, _, _) => -1;
        fixture.FailLaunch = true;
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("windows");
        FinishExplorer(fixture);
        trace.Add((fixture.Model.Alerts.Count == 1 && Path.GetFileName(fixture.Launches[^1]) == "explorer.exe").ToString());
        fixture.FailLaunch = false;
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, -1);
        _ = SendMessage(host.Panel, CommandMessage, FilesChanged, 0);
        host.FileToolbar(Desktop.FilesButton);
        host.FileCommand("windows");
        FinishExplorer(fixture);
        trace.Add((fixture.Launches[^1] == fixture.Data).ToString());
        trace.Add((!fixture.Model.State.IsOpen).ToString());
        return trace;
    }

    /// <summary>Waits for shell resolution before pumping the completion callback.</summary>
    /// <param name="fixture">Private desktop fixture.</param>
    /// <exception cref="TimeoutException">The worker did not complete successfully.</exception>
    private static void FinishExplorer(FilesFixture fixture)
    {
        if (!SpinWait.SpinUntil(() => fixture.Host.ExplorerHandoff.IsCompletedSuccessfully, TimeSpan.FromSeconds(BrowserTimeout)))
        {
            throw new TimeoutException("Explorer selection did not finish.");
        }

        fixture.Host.Drain();
    }
}
