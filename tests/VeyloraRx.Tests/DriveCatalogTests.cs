// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Verifies connected drive search with isolated folders as stand-in volumes.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Label for an incomplete scan.</summary>
    private const string PartialLabel = "Partial";

    /// <summary>Drive search result cap.</summary>
    private const int DriveLimit = 60;

    /// <summary>Search fragment.</summary>
    private const string DriveTerm = "report";

    /// <summary>First fixture entry.</summary>
    private const string ReportName = "report.txt";

    /// <summary>Number of connected synthetic volumes.</summary>
    private const int SharedVolumes = 2;

    /// <summary>Shared persistent catalog filename.</summary>
    private const string SharedCacheName = "Files.dbrx";

    /// <summary>Checks cold publication, persisted warm startup and replacement.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task WarmDriveCache()
    {
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Combine(root.Path, "data")).FullName;
        var report = Path.Combine(volume, ReportName);
        var next = Path.Combine(volume, "next-report.txt");
        await File.WriteAllTextAsync(report, string.Empty);
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1 };
        var updates = new List<int>();
        void Observe() => updates.Add(DriveMatches(catalog).Count);

        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(0);
        await Assert.That(updates[^1]).IsEqualTo(1);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(report);
        updates.Clear();
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(updates[0]).IsEqualTo(1);
        File.Move(report, next);
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(next);
        var limited = new DriveCatalog(root.Path) { Serial = static _ => 1, Budget = 1 };
        await limited.RefreshAsync([volume], false, static () => { }, CancellationToken.None);
        await Assert.That(limited.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(limited).Count).IsEqualTo(0);
        var file = Directory.GetFiles(root.Path, "*.dbrx")[0];
        await File.WriteAllBytesAsync(file, "bad"u8.ToArray());
        await catalog.RefreshAsync([volume], false, Observe, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(next);
    }

    /// <summary>Shares one database while isolating replacement volumes at the same root.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCache()
    {
        using var root = new SessionRoot();
        var first = Path.Combine(root.Path, "first");
        var second = Path.Combine(root.Path, "second");
        var serial = 1U;
        var catalog = new DriveCatalog(root.Path) { Serial = _ => serial, Files = static (path, _) => [Path.Combine(path, ReportName)] };
        var counts = new List<int>();
        void Observe() => counts.Add(DriveMatches(catalog).Count);

        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        var databases = Directory.GetFiles(root.Path, "*.dbrx");
        await Assert.That(databases.Length).IsEqualTo(1);
        await Assert.That(databases[0]).IsEqualTo(Path.Combine(root.Path, SharedCacheName));
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(SharedVolumes);
        serial = SharedVolumes;
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(0);
        serial = 1;
        counts.Clear();
        await catalog.RefreshAsync([first, second], false, Observe, CancellationToken.None);
        await Assert.That(counts[0]).IsEqualTo(SharedVolumes);
    }

    /// <summary>Keeps both published volumes searchable if the final checkpoint cannot replace its file.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCheckpointFailure()
    {
        using var root = new SessionRoot();
        var first = Path.Combine(root.Path, "first");
        var second = Path.Combine(root.Path, "second");
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = static (path, _) => [Path.Combine(path, ReportName)] };
        FileStream? blocker = null;
        void BlockCheckpoint()
        {
            if (blocker is null && DriveMatches(catalog).Count == SharedVolumes)
            {
                blocker = new(Path.Combine(root.Path, SharedCacheName), FileMode.Open, FileAccess.Read, FileShare.Read);
            }
        }

        try
        {
            await catalog.RefreshAsync([first, second], false, BlockCheckpoint, CancellationToken.None);
            await Assert.That(catalog.Status).StartsWith(PartialLabel);
            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        }
        finally
        {
            if (blocker is not null)
            {
                await blocker.DisposeAsync();
            }
        }
    }

    /// <summary>Publishes an in-memory generation when its database destination is obstructed.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveWriteFailure()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => [report] };
        void ObstructWrites() => Directory.CreateDirectory(Path.Combine(root.Path, SharedCacheName));

        await catalog.RefreshAsync([root.Path], false, ObstructWrites, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(report);
    }

    /// <summary>Releases the shared database when scanning is canceled.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SharedDriveCancellation()
    {
        using var root = new SessionRoot();
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = static (_, _) => throw new OperationCanceledException() };
        await Assert.That(() => catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None)).Throws<OperationCanceledException>();
        await using var cache = await DriveCache.OpenAsync(Path.Combine(root.Path, SharedCacheName), CancellationToken.None);
        using var pages = cache.ReadPages(root.Path).GetEnumerator();
        await Assert.That(pages.MoveNext()).IsFalse();
    }

    /// <summary>Access failure on one drive never invalidates a successful result from another.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task PartialDriveCache()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        var unavailable = Path.Combine(root.Path, "unavailable");
        var directory = Path.Combine(root.Path, "blocked");
        await File.WriteAllTextAsync(directory, "busy");
        var catalog = new DriveCatalog(directory) { Serial = static _ => 1, Files = (path, _) => path == unavailable ? throw new UnauthorizedAccessException() : [report] };
        await catalog.RefreshAsync([root.Path, unavailable], false, static () => { }, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(1);
        await Assert.That(DriveCatalog.ReadSerial(Path.GetPathRoot(root.Path)!)).IsNotEqualTo(0U);
    }

    /// <summary>Exercises bounded ranking, duplicate suppression, supersession and streaming publication.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DriveRanking()
    {
        const int FileCount = 4_100;
        using var root = new SessionRoot();
        var paths = new string[FileCount];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = Path.Combine(root.Path, $"{DriveTerm}{i}.txt");
        }

        var catalog = new DriveCatalog(root.Path) { Files = (_, _) => paths, Serial = static _ => 0 };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        var first = new SearchResult(ReportName, paths[0], SearchResultKind.File);
        SearchResult[] local = [first, first];
        await Assert.That(catalog.Search(string.Empty, local, static () => false, CancellationToken.None)).IsSameReferenceAs(local);
        await Assert.That(catalog.Search(DriveTerm, local, static () => true, CancellationToken.None).Count).IsEqualTo(1);
        var many = catalog.Search(DriveTerm, local, static () => false, CancellationToken.None);
        await Assert.That(many.Count).IsEqualTo(DriveLimit);
        await Assert.That(many[1].Target).IsEqualTo(paths[1]);
        var full = new List<SearchResult>();
        foreach (var path in paths.AsSpan(0, DriveLimit + 1).ToArray())
        {
            full.Add(new(ReportName, path, SearchResultKind.File));
        }

        await Assert.That(catalog.Search(DriveTerm, full, static () => false, CancellationToken.None).Count).IsEqualTo(DriveLimit);
        await Assert.That(catalog.Search("4099", [], static () => false, CancellationToken.None)[0].Target).IsEqualTo(paths[^1]);
    }

    /// <summary>Verifies real watch transitions against a populated cache.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task LiveDriveSearch()
    {
        using var root = new SessionRoot();
        var report = Path.Combine(root.Path, ReportName);
        await File.WriteAllTextAsync(report, string.Empty);
        var catalog = new DriveCatalog(Path.Combine(root.Path, "state")) { Roots = () => [root.Path], Serial = static _ => 0 };
        using var signal = new SemaphoreSlim(0);
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        var pump = catalog.RunAsync(() => signal.Release(), timeout.Token);
        catalog.Request();
        try
        {
            while (!catalog.Status.StartsWith("Drive index", StringComparison.Ordinal))
            {
                await signal.WaitAsync(timeout.Token);
            }

            var local = new SearchResult(ReportName, report, SearchResultKind.File);
            await Assert.That(catalog.Search(DriveTerm, [local], static () => false, timeout.Token).Count).IsEqualTo(1);
            var renamed = Path.Combine(root.Path, "new-report.txt");
            File.Move(report, renamed);
            while (DriveMatches(catalog) is not [{ Target: var target }] || target != renamed)
            {
                await signal.WaitAsync(timeout.Token);
            }

            await Assert.That(catalog.Search(DriveTerm, [local], static () => false, timeout.Token).Count).IsEqualTo(1);
            File.Delete(renamed);
            while (DriveMatches(catalog).Count != 0)
            {
                await signal.WaitAsync(timeout.Token);
            }

            await Assert.That(DriveMatches(catalog).Count).IsEqualTo(0);
        }
        finally
        {
            catalog.Stop();
            await pump;
        }
    }

    /// <summary>Exercises cold queries, hotplug and coalesced UI delivery with a private drive.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DrivePublication()
    {
        var trace = await SessionTrace(ObserveDriveSearch);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Verifies setup and shutdown when no scan has run.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task DriveFailures()
    {
        using var root = new SessionRoot();
        var catalog = new DriveCatalog(root.Path);
        catalog.Stop();
        await catalog.RunAsync(static () => { }, CancellationToken.None);
        await Assert.That(DriveCatalog.Recoverable(new InvalidOperationException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new ArgumentException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new System.Text.Json.JsonException())).IsTrue();
        await Assert.That(DriveCatalog.Recoverable(new OperationCanceledException())).IsFalse();
    }

    /// <summary>Validates keyboard escape, real toolbar messages and shutdown during a transfer.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task FilesKeyboard()
    {
        var trace = await SessionTrace(ExerciseFilesKeyboard);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks search callbacks from the window thread.</summary>
    /// <returns>Recorded delivery outcomes.</returns>
    private static List<string> ObserveDriveSearch()
    {
        using var root = new SessionRoot();
        var trace = new List<string>();
        var report = Path.Combine(root.Path, ReportName);
        File.WriteAllText(report, string.Empty);
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var catalog = new DriveCatalog(Path.Combine(root.Path, "cache")) { Roots = () => [root.Path], Serial = static _ => 0 };
        using var host = new Desktop(model, recovery) { Drives = catalog };
        host.Prepare(true);
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("/rep");
        model.Rank = host.Rank;
        model.State.SetQuery("/report");
        bool Ready()
        {
            host.Drain();
            return model.Rows.Exists(row => row.Target == report);
        }

        trace.Add(SpinWait.SpinUntil(Ready, WorkerTimeoutMilliseconds).ToString());
        model.State.SetQuery("/new");
        host.DrivesChanged();
        host.DrivesChanged();
        host.Drain();
        model.State.SetQuery(string.Empty);
        _ = host.Rank("apps", false);
        host.DrivesChanged();
        host.Drain();
        host.RequestRepair();
        var files = host.ProcessRequest(new(1, "open", "files", []));
        trace.Add((files.Result == "Files").ToString());
        const uint DeviceChange = 0x0219;
        _ = VeyloraRx.NativeMethods.SendMessage(host.Bar, DeviceChange, 0x8000, 0);
        host.DeviceChanged(0);
        host.DeviceChanged(0x8004);
        _ = host.Rank(DriveTerm, true);
        host.DrivesChanged();
        host.Drain();
        trace.Add((model.State.Page == ShellPage.Files).ToString());
        catalog.Stop();
        trace.Add(SpinWait.SpinUntil(() => host.DriveWorker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        trace.Add((model.DriveStatus is not null).ToString());
        host.CompleteQueries();
        trace.Add(SpinWait.SpinUntil(() => host.RankingWorker.IsCompletedSuccessfully, WorkerTimeoutMilliseconds).ToString());
        return trace;
    }

    /// <summary>Exercises the actual native notification handlers with owned temporary files.</summary>
    /// <returns>Observations on the private desktop.</returns>
    /// <exception cref="TimeoutException">The worker did not finish creating a folder.</exception>
    private static List<string> ExerciseFilesKeyboard()
    {
        const int Escape = 27;
        const uint Down = 0x100;
        const int Edit = 200;
        const int ViewChoices = 6;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        host.DeviceChanged(0x8000);
        fixture.Open();
        _ = VeyloraRx.NativeMethods.SendMessage(host.Panel, CommandMessage, Desktop.ViewButton, 0);
        var trace = new List<string> { (fixture.Count == ViewChoices).ToString() };
        var key = new NativeMessage { Window = VeyloraRx.NativeMethods.GetDlgItem(host.Panel, Edit), Message = Down, Word = Escape };
        trace.Add(host.RouteKey(key, out _).ToString());
        fixture.Wait(1);
        trace.Add(host.RouteKey(key, out _).ToString());
        trace.Add((fixture.Model.State.Page == ShellPage.Closed).ToString());
        fixture.Open();
        host.Navigate(fixture.Child);
        fixture.Wait(0);
        host.FileCommand("new");
        fixture.Model.State.SetQuery("Shutdown");
        fixture.Choose(0);
        if (!SpinWait.SpinUntil(() => host.FileOperation.IsCompleted, WorkerTimeoutMilliseconds))
        {
            throw new TimeoutException("Create folder did not finish.");
        }

        return trace;
    }

    /// <summary>Runs a search without superseding the request.</summary>
    /// <param name="catalog">Active read image.</param>
    /// <returns>Matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyList<SearchResult> DriveMatches(DriveCatalog catalog) =>
        catalog.Search(DriveTerm, [], static () => false, CancellationToken.None);
}
