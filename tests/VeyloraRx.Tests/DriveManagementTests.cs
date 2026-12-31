// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;

namespace VeyloraRx.Tests;

/// <summary>Checks explicit maintenance of the one shared drive cache.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks memory-only indexing without opening or replacing the saved cache.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DriveMemoryOnly()
    {
        using var root = new SessionRoot();
        var cache = Path.Combine(root.Path, DriveStateDirectory);
        var name = Path.Combine(root.Path, ReportName);
        var catalog = new DriveCatalog(cache) { Persistent = false, Serial = static _ => 1, Files = (_, _) => [name] };
        var token = CancellationToken.None;
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        await Assert.That(Directory.Exists(cache)).IsFalse();
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(name);
        catalog.Persistent = true;
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        var path = Path.Combine(cache, SharedCacheName);
        var before = await File.ReadAllBytesAsync(path, token);
        name = Path.Combine(root.Path, "private-report.txt");
        catalog.Persistent = false;
        var matches = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => matches.Add(DriveMatches(catalog).Count), token);
        await Assert.That(matches[0]).IsEqualTo(0);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(name);
        var after = await File.ReadAllBytesAsync(path, token);
        await Assert.That(before.AsSpan().SequenceEqual(after)).IsTrue();
    }

    /// <summary>Checks launcher and settings controls and the single worker lifetime.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ManageDriveCache()
    {
        var trace = await SessionTrace(CheckDriveControls);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Uses a private desktop and a temporary root.</summary>
    /// <returns>Observed state transitions.</returns>
    private static List<string> CheckDriveControls()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        model.State.Open(ShellPage.Search);
        model.State.SetQuery(">rebuild drive cache");
        model.Project();
        var rebuild = model.Rows[0];
        var trace = new List<string> { (model.Rows.Count == 1 && rebuild.Verb == ShellModel.RebuildVerb).ToString() };
        using (var unavailable = new Desktop(model, recovery))
        {
            unavailable.Prepare(true);
            InvokeIsolatedRow(unavailable, model, rebuild);
            trace.Add((model.State.Page == ShellPage.Notifications).ToString());
        }

        var cache = Path.Combine(root.Path, DriveStateDirectory);
        var catalog = new DriveCatalog(cache) { Roots = () => [root.Path], Serial = static _ => 1, Files = static (path, _) => [Path.Combine(path, ReportName)] };
        using var host = new Desktop(model, recovery) { Drives = catalog };
        host.Prepare(true);
        model.Rank = host.Rank;
        model.State.Open(ShellPage.Settings);
        model.Project();
        var toggle = model.Rows.Find(static row => row.Verb == ShellModel.CacheVerb);
        InvokeIsolatedRow(host, model, toggle);
        model.Reload();
        model.State.Open(ShellPage.Settings);
        model.Project();
        var disabled = model.Rows.Exists(static row => row.Verb == ShellModel.CacheVerb && row.Title.EndsWith("Off", StringComparison.Ordinal));
        trace.Add((disabled && !catalog.Persistent && !model.Settings.PersistDriveCache && host.DriveWorker.IsCompleted).ToString());
        InvokeIsolatedRow(host, model, rebuild);
        var worker = host.DriveWorker;
        trace.Add((model.State.Query == "/" && !worker.IsCompleted).ToString());
        bool Ready()
        {
            host.Drain();
            return model.DriveStatus?.StartsWith("Drive index", StringComparison.Ordinal) == true;
        }

        trace.Add((SpinWait.SpinUntil(Ready, WorkerTimeoutMilliseconds) && !Directory.Exists(cache)).ToString());
        InvokeIsolatedRow(host, model, toggle);
        trace.Add((catalog.Persistent && SpinWait.SpinUntil(Ready, WorkerTimeoutMilliseconds) && File.Exists(Path.Combine(cache, SharedCacheName))).ToString());
        model.State.Open(ShellPage.Settings);
        model.DriveStatus = null;
        host.DrivesChanged();
        host.Drain();
        host.DrivesChanged();
        host.Drain();
        trace.Add(model.Rows.Exists(row => row.Verb == ShellModel.RebuildVerb && row.Metadata == catalog.Status).ToString());
        InvokeIsolatedRow(host, model, rebuild);
        trace.Add(ReferenceEquals(worker, host.DriveWorker).ToString());
        catalog.Stop();
        trace.Add(SpinWait.SpinUntil(() => worker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        host.CompleteQueries();
        trace.Add(SpinWait.SpinUntil(() => host.RankingWorker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        return trace;
    }
}
