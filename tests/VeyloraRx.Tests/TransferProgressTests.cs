// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises live transfer commands on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks cancellation from another window and ignores a late progress message.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SharedTransferProgress()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Seconds = 5;
            const int Bytes = 512;
            const int Later = 1000;
            const int Button = Desktop.ExplorerWindow.CancelTransferButton;
            using var started = new ManualResetEventSlim();
            using var fixture = new FilesFixture(copy: (source, destination, meter) =>
            {
                File.WriteAllText(Path.Join(destination, meter.StagingName!), "active");
                File.WriteAllText(Path.Join(destination, ExplorerFiles.NewStagingName()), "retained");
                meter.Advance(Bytes);
                meter.Notify(0);
                meter.Notify(Environment.TickCount64 + Later);
                started.Set();
                _ = meter.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(Seconds));
                meter.Token.ThrowIfCancellationRequested();
            });
            fixture.Open();
            var host = fixture.Host;
            using var first = host.OpenExplorer(fixture.Data);
            using var second = host.OpenExplorer(fixture.Child);
            WaitBrowser(fixture, first, InitialFileCount);
            WaitBrowser(fixture, second, 0);
            var button = GetDlgItem(first.Window, Button);
            var trace = new List<string> { (IsWindowVisible(button) == 0).ToString() };
            SelectBrowserRow(first, 1);
            first.Activate(FilePart.Copy);
            second.Activate(FilePart.Paste);
            trace.Add(started.Wait(TimeSpan.FromSeconds(Seconds)).ToString());
            trace.Add(DispatchTransfer(host.Bar).ToString());
            second.Activate(FilePart.Refresh);
            WaitBrowser(fixture, second, 1);
            var rows = host.OpenFeed(static (_, _) => { }).Read(fixture.Child, Shelf.FolderOrder.Name, false, 1, CancellationToken.None);
            trace.Add((!rows.Truncated && File.ReadAllText(Path.Join(fixture.Child, rows[0].Name)) == "retained").ToString());
            trace.Add((!DispatchTransfer(host.Bar)).ToString());
            trace.Add((host.TransferLabel?.Contains("512 bytes", StringComparison.Ordinal) == true).ToString());
            trace.Add((IsWindowVisible(button) != 0 && IsWindowVisible(GetDlgItem(second.Window, Button)) != 0).ToString());
            _ = UpdateWindow(first.Window);
            _ = UpdateWindow(button);
            trace.Add(PaintTransferCancel(first, button).ToString());
            _ = SendMessage(first.Window, CommandMessage, Button, button);
            trace.Add((host.TransferLabel == "Cancelling file operation…").ToString());
            fixture.Complete();
            WaitBrowser(fixture, second, InitialFileCount);
            _ = SendMessage(host.Bar, TransferMeter.Changed, 0, 0);
            trace.Add((host.TransferLabel is null && IsWindowVisible(button) == 0).ToString());
            _ = SendMessage(first.Window, CommandMessage, Button, button);
            return trace;
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks counter retention when a progress target closes before notification.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ClosedTransferTarget()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture();
            var window = fixture.Host.OpenExplorer(fixture.Data);
            var meter = new TransferMeter(CancellationToken.None, window.Window);
            window.Dispose();
            meter.CompleteItem();
            var silent = new TransferMeter(CancellationToken.None);
            silent.Advance(long.MaxValue);
            return [(meter.Read().Completed == 1).ToString(), (silent.Read().Bytes == long.MaxValue).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Draws the visible cancel command even when Windows coalesces the paint message.</summary>
    /// <param name="browser">Receiving Explorer window.</param>
    /// <param name="button">Cancel command handle.</param>
    /// <returns>Whether the control had a drawing surface and positive extent.</returns>
    private static bool PaintTransferCancel(Desktop.ExplorerWindow browser, nint button)
    {
        var context = NativeMethods.GetDC(button);
        try
        {
            _ = GetClientRect(button, out var bounds);
            browser.Draw(new DrawRequest { Id = Desktop.ExplorerWindow.CancelTransferButton, Window = button, Context = context, Bounds = bounds });
            return context != 0 && bounds.Right > 0 && bounds.Bottom > 0;
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(button, context);
        }
    }

    /// <summary>Dispatches a single transfer wakeup on the private thread.</summary>
    /// <param name="window">Desktop host.</param>
    /// <returns>Whether a pending message was found.</returns>
    private static unsafe bool DispatchTransfer(nint window)
    {
        NativeMessage message;
        if (NativeMethods.PeekMessageW((nint)(&message), window, TransferMeter.Changed, TransferMeter.Changed, 1) == 0)
        {
            return false;
        }

        _ = DispatchMessage(message);
        return true;
    }

    /// <summary>Checks delivery to the private desktop queue.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Reads a restricted message range without blocking.</summary>
        /// <param name="message">Result.</param>
        /// <param name="window">Target window.</param>
        /// <param name="first">First message.</param>
        /// <param name="last">Last message.</param>
        /// <param name="flags">Removal flags.</param>
        /// <returns>Nonzero for a message.</returns>
        [LibraryImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int PeekMessageW(nint message, nint window, uint first, uint last, uint flags);
    }
}
