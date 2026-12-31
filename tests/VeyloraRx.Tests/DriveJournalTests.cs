// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Verifies unchanged volume reuse against real ReactiveDB files.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Only a committed, matching journal position can skip directory enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DriveJournalReuse()
    {
        using var root = new SessionRoot();
        var folder = Path.Join(root.Path, DriveStateDirectory);
        var file = Path.Join(root.Path, ReportName);
        var scans = 0;
        var next = 1L;
        var identity = 1L;
        var token = CancellationToken.None;
        IEnumerable<string> Inventory(string _, CancellationToken lifetime)
        {
            lifetime.ThrowIfCancellationRequested();
            scans++;
            return [file];
        }

        var catalog = new DriveCatalog(folder) { Files = Inventory, Serial = static _ => 1, Journal = (_, _) => (identity, next) };
        Task Refresh() => catalog.RefreshAsync([root.Path], false, static () => { }, token);
        await Refresh();
        await Refresh();
        await Assert.That(scans).IsEqualTo(1);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(file);
        next++;
        var sizes = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => sizes.Add(DriveMatches(catalog).Count), token);
        await Assert.That(sizes[0]).IsEqualTo(0);
        await Assert.That(scans).IsEqualTo(SharedVolumes);
        identity++;
        await Refresh();
        await Assert.That(scans).IsEqualTo(SharedVolumes + 1);
        await catalog.RefreshAsync([root.Path], false, static () => { }, token, true);
        await Assert.That(scans).IsEqualTo(SharedVolumes + SharedVolumes);
        var reduced = new DriveCatalog(folder) { Budget = 1, Files = Inventory, Serial = static _ => 1, Journal = catalog.Journal };
        await reduced.RefreshAsync([root.Path], false, static () => { }, token);
        await Assert.That(DriveMatches(reduced).Count).IsEqualTo(0);
        await Refresh();
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(1);
    }

    /// <summary>Rejects changed journal identities or lost access at either end of a scan.</summary>
    /// <param name="lost">Whether journal access disappears.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DriveJournalInterrupted(bool lost)
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var folder = Path.Join(root.Path, DriveStateDirectory);
        var file = Path.Join(root.Path, ReportName);
        (long JournalId, long Next)? position = (1, 1);
        var replace = false;
        IEnumerable<string> Inventory(string _, CancellationToken lifetime)
        {
            lifetime.ThrowIfCancellationRequested();
            if (replace)
            {
                position = lost ? null : (SharedVolumes, 1);
            }

            return [file];
        }

        var catalog = new DriveCatalog(folder) { Files = Inventory, Serial = static _ => 1, Journal = (_, _) => position };
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        position = null;
        var visible = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => visible.Add(DriveMatches(catalog).Count), token);
        await Assert.That(visible[0]).IsEqualTo(0);
        position = (1, 1);
        replace = true;
        await catalog.RefreshAsync([root.Path], false, static () => { }, token, true);
        await using var db = await DriveCache.OpenAsync(Path.Join(folder, SharedCacheName), token);
        var row = db.ReadGeneration(Path.Join(root.Path, "00000001"));
        await Assert.That(row.Cursor.HasValue).IsFalse();
    }

    /// <summary>Journal movement and unavailable directories cannot stamp a generation as reusable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DriveJournalUnstable()
    {
        using var root = new SessionRoot();
        var folder = Path.Join(root.Path, DriveStateDirectory);
        var path = Path.Join(root.Path, "gone");
        var position = 0L;
        var token = CancellationToken.None;
        var catalog = new DriveCatalog(folder) { Serial = static _ => 1, Journal = (_, _) => (1, Interlocked.Increment(ref position)) };
        await catalog.RefreshAsync([path], false, static () => { }, token);
        _ = Directory.CreateDirectory(path);
        var file = Path.Join(path, ReportName);
        await File.WriteAllTextAsync(file, string.Empty, token);
        await catalog.RefreshAsync([path], false, static () => { }, token);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(1);
        await using var db = await DriveCache.OpenAsync(Path.Join(folder, SharedCacheName), token);
        var row = db.ReadGeneration(Path.Join(path, "00000001"));
        await Assert.That(row.Pages.Count).IsEqualTo(1);
        await Assert.That(row.Cursor.HasValue).IsFalse();
    }

    /// <summary>Unavailable optional journal access leaves ordinary local scans functional.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DriveJournalFallback()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        await Assert.That(DriveCatalog.ReadJournal(drive, token).HasValue).IsTrue();
        await Assert.That(DriveCatalog.ReadContentChanges(drive, default, default, token)).IsFalse();
        await Assert.That(DriveCatalog.QueryJournal(drive, DriveType.Network, token).HasValue).IsFalse();
        var volume = Path.Join(root.Path, "data");
        _ = Directory.CreateDirectory(volume);
        await File.WriteAllTextAsync(Path.Join(volume, ReportName), string.Empty, token);
        var error = new System.ComponentModel.Win32Exception();
        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Serial = static _ => 1, Journal = (_, _) => throw error };
        await catalog.RefreshAsync([volume], false, static () => { }, token);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(1);
        var damaged = new DriveCatalog(root.Path) { Serial = static _ => 1, Journal = static (_, _) => throw new InvalidDataException() };
        await damaged.RefreshAsync([volume], false, static () => { }, token);
        await Assert.That(DriveMatches(damaged).Count).IsEqualTo(1);
    }
}
