// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks native paint routing under pressure.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Keeps browser-specific artwork alive until both the compact and independent file views close.</summary>
    /// <returns>Ownership checks from the private desktop.</returns>
    [Test]
    public async Task SharedBrowserIconLifetime()
    {
        var trace = await SessionTrace(static () =>
        {
            const int SharedIcon = 32_512;
            const int Timeout = 5000;
            using var root = new SessionRoot();
            var file = Path.Join(root.Path, "preview.veytest");
            File.WriteAllText(file, string.Empty);
            using var model = new ShellModel(root.Path, root.Path);
            using var recovery = new RecoverySession(new NoTakeover());
            Windows.ApplicationIcon? loaded = null;
            using var host = new Desktop(model, recovery, iconLoader: (_, path, _) =>
            {
                var result = new Windows.ApplicationIcon(LoadIcon(0, SharedIcon), static _ => true);
                if (path == file)
                {
                    _ = Interlocked.CompareExchange(ref loaded, result, null);
                }

                return result;
            })
            { CloudFolders = static () => [], CreateFeed = publish => new(publish) { Roots = () => [root.Path] } };
            host.Prepare(true);
            model.State.Open(ShellPage.Files);
            using var first = host.OpenExplorer(root.Path);
            using var second = host.OpenExplorer(root.Path);
            var ready = PrimeIconWindows(host, first, second);
            if (!SpinWait.SpinUntil(() => Volatile.Read(ref loaded) is not null, Timeout))
            {
                throw new TimeoutException("The browser did not request the file icon.");
            }

            const uint Close = 0x0010;
            var icon = Volatile.Read(ref loaded)!;
            _ = SendMessage(first.Window, Close, 0, 0);
            var peer = !icon.IsClosed;
            _ = SendMessage(second.Window, Close, 0, 0);
            var compact = !icon.IsClosed;
            model.State.Open(ShellPage.Search);
            var released = SpinWait.SpinUntil(() => icon.IsClosed, Timeout);
            return [ready.ToString(), peer.ToString(), compact.ToString(), released.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Cached redraws settle while outstanding demand still loads a fresh icon.</summary>
    /// <returns>Results from the isolated desktop.</returns>
    [Test]
    public async Task SaturatedCompletionPaint()
    {
        var trace = await SessionTrace(CheckSaturatedPaint);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Settles ordinary initial paints on two independent native Explorer windows.</summary>
    /// <param name="host">Isolated desktop.</param>
    /// <param name="first">First browser.</param>
    /// <param name="second">Second browser.</param>
    /// <returns>Whether both windows received their folder listing.</returns>
    private static bool PrimeIconWindows(Desktop host, Desktop.ExplorerWindow first, Desktop.ExplorerWindow second)
    {
        var ready = SpinWait.SpinUntil(
            () =>
            {
                host.Drain();
                return first.Ready && second.Ready;
            },
            TimeSpan.FromSeconds(BrowserTimeout));
        foreach (var browser in host.Explorers.Values)
        {
            _ = UpdateWindow(browser.Window);
            _ = UpdateWindow(GetDlgItem(browser.Window, Desktop.FolderList));
        }

        return ready;
    }

    /// <summary>Drives the launcher past its working set and sends real completion messages.</summary>
    /// <returns>Worker progress, cache-only miss and outstanding paint checks.</returns>
    private static List<string> CheckSaturatedPaint()
    {
        const int Rows = 129;
        const int Passes = 4;
        const int Timeout = 5000;
        const int Shared = 32_512;
        const string Completion = "completion-only.pdf";
        const string Navigation = "navigation.pdf";
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var observed = new ConcurrentDictionary<string, bool>();
        using var host = new Desktop(model, recovery, iconLoader: (_, path, _) =>
        {
            observed[path] = true;
            return new(LoadIcon(0, Shared), static _ => true);
        })
        { CloudFolders = static () => [], CreateFeed = publish => new(publish) { Roots = () => [root.Path] } };

        host.Prepare(true);
        using var first = host.OpenExplorer(root.Path);
        using var second = host.OpenExplorer(root.Path);
        var browsers = PrimeIconWindows(host, first, second);
        model.State.Open(ShellPage.Search);
        void SetTarget(string path)
        {
            model.Rows.Clear();
            model.Rows.Add(new(path, RoutingShelfVerb, path));
        }

        for (var index = 0; index < Rows; index++)
        {
            SetTarget($"sample-{index}.pdf");
            _ = InvalidateRect(host.Panel, 0, 0);
            _ = UpdateWindow(host.Panel);
        }

        var loaded = SpinWait.SpinUntil(() => observed.ContainsKey($"sample-{Rows - 1}.pdf"), Timeout);
        _ = UpdateWindow(GetDlgItem(host.Panel, ResultsControl));
        SetTarget(Completion);
        for (var pass = 0; pass < Passes; pass++)
        {
            _ = SendMessage(host.Panel, Desktop.IconsMessage, 0, 0);
            _ = UpdateWindow(host.Panel);
        }

        SetTarget(Navigation);
        _ = InvalidateRect(host.Panel, 0, 0);
        _ = SendMessage(host.Panel, Desktop.IconsMessage, 0, 0);
        _ = UpdateWindow(host.Panel);
        var advanced = SpinWait.SpinUntil(() => observed.ContainsKey(Navigation), Timeout);
        return [(browsers && loaded).ToString(), (!observed.ContainsKey(Completion)).ToString(), advanced.ToString()];
    }
}
