// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;
using VeyloraRx.Search;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Drives package changes through a private desktop and the real background worker.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks the Shell message refreshes a snapshot, preserves unchanged generations and handles removal.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PackageChangeRefreshesWorker()
    {
        var trace = await SessionTrace(ObservePackages);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True");
    }

    /// <summary>Substitutes only notification decoding and inventory data on an isolated desktop.</summary>
    /// <returns>The worker observations.</returns>
    private static List<string> ObservePackages()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var reads = 0;
        var remove = 0;
        var options = new SearchIndexOptions
        {
            ApplicationRoots = [],
            FileRoots = [],
            InstalledApplications = _ =>
            {
                var count = Interlocked.Increment(ref reads);
                return count == 1 || Volatile.Read(ref remove) != 0
                    ? []
                    : [new("Fixture", $"{Windows.PackageCatalog.Prefix}fixture", SearchResultKind.Application)];
            },
        };
        using var host = new Desktop(model, recovery) { IndexOptions = options, CommandEndpoint = $"VeyloraRx.Tests.{Guid.NewGuid():N}" };
        host.Prepare(true, true);
        var trace = new List<string> { (host.ReadPackageChange is not null).ToString() };
        host.ReadPackageChange = static (word, _) => word != 0;
        using var lifetime = new CancellationTokenSource();
        host.BuildIndex(lifetime.Token);
        host.Drain();
        trace.Add((model.Index?.Count == 0).ToString());
        _ = SendMessage(host.Bar, Desktop.PackagesMessage, 0, 0);
        _ = SendMessage(host.Bar, Desktop.PackagesMessage, 1, 0);
        trace.Add(WaitForPackages(host, () => model.Index?.Count == 1).ToString());
        var previous = model.Index;
        const int ThirdRead = 3;
        _ = SendMessage(host.Bar, Desktop.PackagesMessage, 1, 0);
        trace.Add(WaitForPackages(host, () => Volatile.Read(ref reads) >= ThirdRead).ToString());
        Volatile.Write(ref remove, 1);
        _ = SendMessage(host.Bar, Desktop.PackagesMessage, 1, 0);
        trace.Add(WaitForPackages(host, () => model.Index?.Count == 0).ToString());
        trace.Add((previous?.Count == 1).ToString());
        lifetime.Cancel();
        _ = WaitForPackages(host, () => host.RefreshWorker.IsCompleted);
        return trace;
    }

    /// <summary>Waits with a bound while draining owner-thread callbacks.</summary>
    /// <param name="host">Private shell.</param>
    /// <param name="ready">Required worker state.</param>
    /// <returns>Whether the state arrived before timeout.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool WaitForPackages(Desktop host, Func<bool> ready) => SpinWait.SpinUntil(
        () =>
        {
            host.Drain();
            return ready();
        },
        WorkerTimeoutMilliseconds);
}
