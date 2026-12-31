// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks reuse of persistent filename pages after verified content-only journal changes.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Journal fixture value for Accepted.</summary>
    private const int RangeAccepted = 0;

    /// <summary>Journal fixture value for Changed.</summary>
    private const int RangeChanged = 1;

    /// <summary>Journal fixture value for Unavailable.</summary>
    private const int RangeUnavailable = 2;

    /// <summary>Journal fixture value for DifferentJournal.</summary>
    private const int RangeDifferentJournal = 3;

    /// <summary>Journal fixture value for Reversed.</summary>
    private const int RangeReversed = 4;

    /// <summary>Journal fixture value for ForcedRepair.</summary>
    private const int RangeForcedRepair = 5;

    /// <summary>Journal fixture value for Unchanged.</summary>
    private const int RangeUnchanged = 6;

    /// <summary>Journal fixture value for Lost.</summary>
    private const int RangeLost = 7;

    /// <summary>Journal fixture value for Malformed.</summary>
    private const int RangeMalformed = 8;

    /// <summary>Journal fixture value for Initial.</summary>
    private const long RangeInitial = 10;

    /// <summary>Journal fixture value for Advanced.</summary>
    private const long RangeAdvanced = 20;

    /// <summary>Publishes confirmed content-only pages early and reconciles all intervals with a scan.</summary>
    /// <param name="mode">The simulated journal interval or failure.</param>
    /// <returns>Asynchronous verification.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    public async Task DriveContentJournalReuse(int mode)
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var file = Path.Join(root.Path, ReportName);
        await File.WriteAllTextAsync(file, "original content", token);
        var scans = 0;
        var checks = new List<((long JournalId, long Next) Start, (long JournalId, long Next) End)>();
        (long JournalId, long Next)? position = (1L, RangeInitial);
        IEnumerable<string> Inventory(string _, CancellationToken lifetime)
        {
            lifetime.ThrowIfCancellationRequested();
            scans++;
            return [file];
        }

        bool ContentOnly(string _, (long JournalId, long Next) start, (long JournalId, long Next) end, CancellationToken lifetime)
        {
            lifetime.ThrowIfCancellationRequested();
            checks.Add((start, end));
            return mode switch
            {
                RangeUnavailable => throw new System.ComponentModel.Win32Exception(),
                RangeMalformed => throw new InvalidDataException(),
                _ => mode != RangeChanged,
            };
        }

        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Files = Inventory, Serial = static _ => 1, Journal = (_, _) => position, ContentOnly = ContentOnly };
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        await File.WriteAllTextAsync(file, "updated content", token);
        position = mode switch
        {
            RangeLost => null,
            RangeDifferentJournal => (SharedVolumes, RangeAdvanced),
            RangeReversed => (1, RangeInitial - 1),
            RangeUnchanged => (1, RangeInitial),
            _ => (1, RangeAdvanced),
        };
        var snapshots = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => snapshots.Add(DriveMatches(catalog).Count), token, mode == RangeForcedRepair);
        await Assert.That(scans).IsEqualTo(mode == RangeUnchanged ? 1 : SharedVolumes);
        await Assert.That(snapshots[0]).IsEqualTo(mode is RangeAccepted or RangeUnchanged ? 1 : 0);
        await Assert.That(checks.Count).IsEqualTo(mode is RangeAccepted or RangeChanged or RangeUnavailable or RangeMalformed ? 1 : 0);
        if (checks.Count > 0)
        {
            await Assert.That(checks[0].Start).IsEqualTo((1L, RangeInitial));
            await Assert.That(checks[0].End).IsEqualTo((1L, RangeAdvanced));
        }

        await CheckUpdatedText(catalog, file, token);
    }

    /// <summary>Reaches the result limit using only the live overlay, with no packed candidates.</summary>
    /// <returns>Assertions after the watcher publishes the new files.</returns>
    [Test]
    public async Task DriveOverlayLimit()
    {
        using var root = new SessionRoot();
        using var timeout = new CancellationTokenSource(WorkerTimeoutMilliseconds);
        using var signal = new SemaphoreSlim(0);
        var token = timeout.Token;
        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Roots = () => [root.Path], Serial = static _ => 0, Files = static (_, _) => [] };
        var pump = catalog.RunAsync(() => signal.Release(), token);
        catalog.Request();
        try
        {
            while (!catalog.Status.StartsWith(CompleteDriveLabel, StringComparison.Ordinal))
            {
                await signal.WaitAsync(token);
            }

            const string Query = "ext:txt";
            await Assert.That(catalog.Search(Query, [], static () => false, token).Count).IsEqualTo(0);
            for (var index = 0; index <= DriveLimit; index++)
            {
                await File.WriteAllTextAsync(Path.Join(root.Path, $"overlay{index}.txt"), string.Empty, token);
            }

            int count;
            do
            {
                await signal.WaitAsync(token);
                count = catalog.Search(Query, [], static () => false, token).Count;
            }
            while (count < DriveLimit);

            await Assert.That(count).IsEqualTo(DriveLimit);
        }
        finally
        {
            catalog.Stop();
            await pump;
        }
    }

    /// <summary>Checks that content search reads the updated file even with reused filenames.</summary>
    /// <param name="catalog">Published drive image.</param>
    /// <param name="file">Updated path.</param>
    /// <param name="token">Search lifetime.</param>
    /// <returns>Asynchronous assertions.</returns>
    private static async Task CheckUpdatedText(DriveCatalog catalog, string file, CancellationToken token)
    {
        var found = catalog.Search("ext:txt content:updated", [], static () => false, token);
        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[0].Target).IsEqualTo(file);
    }
}
