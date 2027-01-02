// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks presentation-only extension hiding and safe drag cancellation.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks common and ambiguous names and the warmed rendering path.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerFileNamePrefixes()
    {
        const int Iterations = 1024;
        const string Stem = "Résumé.更新";
        var file = new Tile($"{Stem}.PdF", "file", string.Empty);
        var folder = new Tile("Reports.txt", BrowseLocation, string.Empty);
        await Assert.That(ExplorerFileName.Length(file, true)).IsEqualTo(file.Title.Length);
        await Assert.That(ExplorerFileName.Length(folder, false)).IsEqualTo(folder.Title.Length);
        foreach (var name in new[] { ".txt", ".settings.txt", "   .txt", "LICENSE", "notice.txt.exe", "report.pdf.lnk", "test.", "project.custom" })
        {
            var entry = new Tile(name, "file", string.Empty);
            await Assert.That(ExplorerFileName.Length(entry, false)).IsEqualTo(name.Length);
        }

        await Assert.That(ExplorerFileName.Length(file, false)).IsEqualTo(Stem.Length);
        var total = 0;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            total += ExplorerFileName.Length(file, false);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(total).IsEqualTo(Iterations * Stem.Length);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Cancels an armed icon before Windows can receive its file references.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task RevealCancelsExplorerDrag()
    {
        var trace = await SessionTrace(static () =>
        {
            const uint SessionChange = 0x02B1;
            const int SessionLock = 7;
            const uint Move = 0x200;
            const int Far = 4096;
            const int Bits = 16;
            var calls = 0;
            using var signal = new ManualResetEvent(false);
            using var fixture = new FilesFixture(reveal: signal, drag: (_, _, _) =>
            {
                calls++;
                return string.Empty;
            });
            var host = fixture.Host;
            using var browser = host.OpenExplorer(fixture.Data);
            WaitBrowser(fixture, browser, InitialFileCount);
            var list = GetDlgItem(browser.Window, Desktop.FolderList);
            var press = new NativeMessage { Window = list, Message = 0x201, Word = 1, Data = (1 << Bits) | 1 };
            var results = new List<string>();
            void MoveFar() => _ = SendMessage(browser.Window, Move, 1, Far);
            results.Add(browser.Key(press).ToString());
            _ = SendMessage(host.Bar, SessionChange, SessionLock, 0);
            MoveFar();
            results.Add(browser.Key(press).ToString());
            _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
            MoveFar();
            results.Add(browser.Key(press).ToString());
            _ = signal.Set();
            MoveFar();
            results.Add((calls == 0 && !signal.WaitOne(0)).ToString());
            results.Add(browser.Key(press).ToString());
            MoveFar();
            results.Add((calls == 1).ToString());
            return results;
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }
}
