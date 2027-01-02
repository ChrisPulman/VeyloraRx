// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks file searches and direct entry points on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Verifies bare wildcard routing, continuation and a new query after loading more results.</summary>
    /// <returns>Observed launcher behavior.</returns>
    [Test]
    public async Task LauncherFileBatches()
    {
        var trace = await SessionTrace(CheckLauncherFiles);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks the launcher button and registered shortcut command use independent windows.</summary>
    /// <returns>Observed command routes.</returns>
    [Test]
    public async Task DirectFileWindows()
    {
        var trace = await SessionTrace(CheckDirectFileWindows);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Drives the same input, selection and worker callbacks as the launcher.</summary>
    /// <returns>Observed search results.</returns>
    private static List<string> CheckLauncherFiles()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        const int Total = DriveLimit + DriveLimit + 1;
        var paths = new string[Total];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = Path.Combine(root.Path, $"report{i}.md");
        }

        var catalog = new DriveCatalog(Path.Combine(root.Path, "cache")) { Roots = () => [root.Path], Files = (_, _) => paths, Serial = static _ => 0 };
        using var host = new Desktop(model, recovery) { Drives = catalog };
        host.Prepare(true);
        model.Rank = host.Rank;
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("*.md");
        var trace = new List<string>();
        bool Ready(int count) => SpinWait.SpinUntil(
            () =>
            {
                host.Drain();
                return model.Rows.FindLastIndex(static row => row.Metadata is not null) == count - 1;
            },
            WorkerTimeoutMilliseconds);

        trace.Add(Ready(DriveLimit).ToString());
        for (var index = DriveLimit; index < Total; index += DriveLimit)
        {
            var more = model.Rows[index];
            trace.Add((more.Verb == ShellModel.MoreFiles && TileText.Hint(more).Contains("next", StringComparison.Ordinal)
                && TileText.Action(more) == "Show more" && TileText.Icon(more).Length > 0).ToString());
            model.State.Select(index);
            host.AcceptSelection(Environment.TickCount64);
            trace.Add(Ready(Math.Min(index + DriveLimit, Total)).ToString());
        }

        trace.Add((!model.Rows.Exists(static row => row.Verb == ShellModel.MoreFiles) && Array.TrueForAll(paths, path => model.Rows.Exists(row => row.Target == path))).ToString());
        model.State.SetQuery("report?.md");
        const int Digits = 10;
        trace.Add(Ready(Digits).ToString());
        trace.Add((model.VisibleFiles == DriveLimit).ToString());
        catalog.Stop();
        host.CompleteQueries();
        return trace;
    }

    /// <summary>Exercises the header and both window shortcuts without taking over the desktop.</summary>
    /// <returns>Window identities and calculator behavior.</returns>
    private static List<string> CheckDirectFileWindows()
    {
        const uint Shortcut = 0x0312;
        const int Pair = 2;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        var model = fixture.Model;
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("file explorer");
        var trace = new List<string> { (model.Rows[0].Verb == ShortcutGuide.BrowserVerb && model.Rows.Exists(static row => row.Verb == "explorer")).ToString() };
        model.State.SetQuery("2*3");
        trace.Add(model.Rows.Exists(static row => row.Target == "6").ToString());
        _ = SendMessage(host.Panel, CommandMessage, Desktop.FileWindowButton, 0);
        trace.Add((host.Explorers.Count == 1 && !model.State.IsOpen).ToString());
        _ = SendMessage(host.Bar, Shortcut, Desktop.FileWindowButton, 0);
        trace.Add((host.Explorers.Count == Pair).ToString());
        fixture.FailFeed = true;
        _ = SendMessage(host.Bar, Shortcut, Desktop.FileWindowButton, 0);
        trace.Add((host.Explorers.Count == Pair && model.State.Page == ShellPage.Notifications).ToString());
        return trace;
    }
}
