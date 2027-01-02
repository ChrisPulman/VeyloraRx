// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Verifies atomic service handoff through a real temporary ReactiveDB cache.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Restricts service discovery to a complete drive root.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DriveServiceRoot()
    {
        await Assert.That(DriveCatalog.ServiceDrive(string.Empty)).IsNull();
        await Assert.That(DriveCatalog.ServiceDrive(@"\\server\share\")).IsNull();
        await Assert.That(DriveCatalog.ServiceDrive(@"D:\folder")).IsNull();
        await Assert.That(DriveCatalog.ServiceDrive(@"d:\")).IsEqualTo('D');
    }

    /// <summary>Reports incomplete traversal even when an unavailable root yields no names.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MissingDriveIsPartial()
    {
        using var folder = new SessionRoot();
        var root = Path.Join(folder.Path, "unavailable");
        var catalog = new DriveCatalog(folder.Path) { Serial = static _ => 1, Journal = static (_, _) => (1L, RangeInitial) };
        await catalog.RefreshAsync([root], false, static () => { }, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        _ = Directory.CreateDirectory(root);
        var file = Path.Join(root, ReportName);
        await File.WriteAllTextAsync(file, string.Empty);
        await catalog.RefreshAsync([root], false, static () => { }, CancellationToken.None);
        await Assert.That(catalog.Status).StartsWith(CompleteDriveLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(file);
    }

    /// <summary>Checks whole-generation acceptance, local fallback and persistence.</summary>
    /// <param name="scenario">Service response or transport error.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("accepted")]
    [Arguments("advanced")]
    [Arguments("regressed")]
    [Arguments("foreign")]
    [Arguments("absent")]
    [Arguments("serial")]
    [Arguments("journal")]
    [Arguments("moved")]
    [Arguments("truncated")]
    [Arguments("corrupt")]
    [Arguments("budget")]
    [Arguments("timeout")]
    [Arguments("cancelled")]
    [Arguments("repair")]
    public async Task DriveServiceImage(string scenario)
    {
        using var folder = new SessionRoot();
        var root = Path.GetPathRoot(folder.Path)!;
        var first = Path.Join(folder.Path, ReportName);
        var second = Path.Join(folder.Path, "second-report.txt");
        var fallback = Path.Join(folder.Path, "new-report.txt");
        var page = DrivePage.Create([first]).Data;
        var tail = DrivePage.Create([second]).Data;
        var scans = 0;
        var fetches = 0;
        var received = new List<string>();
        var catalog = new DriveCatalog(folder.Path)
        {
            Budget = scenario == "budget" ? tail.Length : page.Length + tail.Length,
            Serial = static _ => 1,
            Journal = (_, _) => ServicePosition(fetches == 0 ? string.Empty : scenario),
            Files = (_, _) =>
            {
                scans++;
                return [fallback];
            },
            Fetch = (_, _, token) =>
            {
                fetches++;
                return ServiceReply(scenario, page, tail, token);
            },
        };
        await catalog.RefreshAsync([root], false, () => ObserveService(catalog, received), CancellationToken.None, scenario == "repair");
        var accepted = scenario is "accepted" or "advanced";
        await Assert.That(scans).IsEqualTo(accepted ? 0 : 1);
        await Assert.That(fetches).IsEqualTo(scenario == "repair" ? 0 : 1);
        await Assert.That(received.Contains(first)).IsEqualTo(accepted);
        await Assert.That(received.Contains(second)).IsEqualTo(accepted);
        await Assert.That(received.Contains(fallback)).IsEqualTo(!accepted);
        if (!accepted)
        {
            return;
        }

        received.Clear();
        await catalog.RefreshAsync([root], false, () => ObserveService(catalog, received), CancellationToken.None);
        await Assert.That(fetches).IsEqualTo(1);
        await Assert.That(scans).IsEqualTo(0);
        await Assert.That(received.Contains(second)).IsTrue();
    }

    /// <summary>Rejects a checkpoint that becomes stale while decoding a service or cached generation.</summary>
    /// <param name="service">Whether to supply the stale pages over the service boundary.</param>
    /// <param name="reset">Whether the journal was replaced instead of advancing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task JournalChangesDuringRestore(bool service, bool reset)
    {
        using var folder = new SessionRoot();
        var root = service ? Path.GetPathRoot(folder.Path)! : folder.Path;
        var stale = Path.Join(folder.Path, ReportName);
        var fresh = Path.Join(folder.Path, "fresh-report.txt");
        var page = DrivePage.Create([stale]).Data;
        var received = new List<string>();
        const int ServiceSamples = 2;
        var samples = 0;
        var stableSamples = service ? ServiceSamples : 1;
        var moved = reset ? (long.MaxValue, RangeInitial) : (1L, RangeAdvanced);
        var scans = 0;
        var priming = !service;
        var catalog = new DriveCatalog(folder.Path)
        {
            Serial = static _ => 1,
            Journal = (_, _) =>
            {
                samples++;
                return priming || samples <= stableSamples ? (1L, RangeInitial) : moved;
            },
            Files = (_, _) =>
            {
                scans++;
                return [priming ? stale : fresh];
            },
            Fetch = (_, _, _) => Task.FromResult<NtfsImage?>(new(1, (1, RangeInitial), [page])),
        };
        if (priming)
        {
            await catalog.RefreshAsync([root], false, static () => { }, CancellationToken.None);
            priming = false;
            samples = 0;
            scans = 0;
        }

        Task Refresh() => catalog.RefreshAsync([root], false, () => ObserveService(catalog, received), CancellationToken.None);
        await Refresh();
        await Assert.That(received.Contains(stale)).IsFalse();
        await Assert.That(received.Contains(fresh)).IsTrue();
        received.Clear();
        await Refresh();
        await Assert.That(received.Contains(fresh)).IsTrue();
        await Assert.That(received.Contains(stale)).IsFalse();

        // The service fallback spanned the journal change, so its first scan cannot certify a checkpoint.
        const int UnverifiedScans = 2;
        await Assert.That(scans).IsEqualTo(service ? UnverifiedScans : 1);
    }

    /// <summary>Simulates the local volume journal sample.</summary>
    /// <param name="scenario">Post-transfer state, empty before transfer.</param>
    /// <returns>Journal identity and watermark.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (long JournalId, long Next) ServicePosition(string scenario) =>
        scenario switch
        {
            "advanced" or "moved" => (1L, RangeAdvanced),
            "regressed" => (1L, RangeInitial - 1),
            "foreign" => (long.MaxValue, RangeInitial),
            _ => (1L, RangeInitial),
        };

    /// <summary>Captures every published result.</summary>
    /// <param name="catalog">Drive catalog.</param>
    /// <param name="received">Published paths.</param>
    private static void ObserveService(DriveCatalog catalog, List<string> received)
    {
        foreach (var item in DriveMatches(catalog))
        {
            received.Add(item.Target);
        }
    }

    /// <summary>Builds the simulated wire result.</summary>
    /// <param name="scenario">Failure or success condition.</param>
    /// <param name="page">First page.</param>
    /// <param name="tail">Last page.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>Service result.</returns>
    /// <exception cref="EndOfStreamException">Truncated reply.</exception>
    /// <exception cref="TimeoutException">Expired request.</exception>
    /// <exception cref="OperationCanceledException">Cancelled service connection.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<NtfsImage?> ServiceReply(string scenario, byte[] page, byte[] tail, CancellationToken token) =>
        Task.FromResult<NtfsImage?>(scenario switch
        {
            "advanced" => new(1, (1, RangeAdvanced), [page, tail]),
            "regressed" => new(1, (1, RangeInitial - 1), [page]),
            "foreign" => new(1, (long.MaxValue, RangeInitial), [page]),
            "absent" => null,
            "serial" => new(uint.MaxValue, (1, RangeInitial), [page]),
            "journal" => new(1, (1, RangeAdvanced), [page]),
            "truncated" => throw new EndOfStreamException(),
            "corrupt" => new(1, (1, RangeInitial), [page, [1]]),
            "timeout" => throw new TimeoutException(),
            "cancelled" => throw new OperationCanceledException(token),
            _ => new(1, (1, RangeInitial), [page, tail]),
        });
}
