// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Verifies recovery when the database itself is unreadable.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Only one replacement is allowed for a damaged checkpoint.</summary>
    private const string RecoveryCacheName = "Files.recovered.dbrx";

    /// <summary>Rebuilds a shared index while preserving the original checkpoint and journal.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RecoversUnreadableCheckpoint()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var primary = Path.Combine(root.Path, SharedCacheName);
        var fallback = Path.Combine(root.Path, RecoveryCacheName);
        var journal = Directory.CreateDirectory($"{primary}.wal");
        var segment = Path.Combine(journal.FullName, "evidence.bin");
        await File.WriteAllBytesAsync(primary, [1], token);
        await File.WriteAllBytesAsync(segment, [0, 1], token);
        var first = Path.Combine(root.Path, "first");
        var second = Path.Combine(root.Path, "second");
        var catalog = NewCatalog(root.Path);
        await catalog.RefreshAsync([first, second], false, static () => { }, token);
        await Assert.That(DriveMatches(catalog).Count).IsEqualTo(SharedVolumes);
        await Assert.That(catalog.Status).StartsWith(CompleteDriveLabel);
        await Assert.That(File.Exists(fallback)).IsTrue();
        var restarted = NewCatalog(root.Path);
        var counts = new List<int>();
        await using (var held = File.Open(primary, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await restarted.RefreshAsync([first, second], false, () => counts.Add(DriveMatches(restarted).Count), token);
        }

        await Assert.That(counts[0]).IsEqualTo(SharedVolumes);
        await Assert.That(restarted.Status).StartsWith(CompleteDriveLabel);
        var original = await File.ReadAllBytesAsync(primary, token);
        var retained = await File.ReadAllBytesAsync(segment, token);
        await Assert.That(original.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1])).IsTrue();
        await Assert.That(retained.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0, 1])).IsTrue();
    }

    /// <summary>Preserves a valid primary checkpoint when a later journal segment cannot be replayed.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RecoversUnreadableJournal()
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        var primary = Path.Combine(root.Path, SharedCacheName);
        var fallback = Path.Combine(root.Path, RecoveryCacheName);
        var seed = NewCatalog(root.Path);
        await seed.RefreshAsync([root.Path], false, static () => { }, token);
        var checkpoint = await File.ReadAllBytesAsync(primary, token);
        var journal = Directory.CreateDirectory($"{primary}.wal");
        var segment = Path.Combine(journal.FullName, "00000000000000000002.wal");
        await File.WriteAllBytesAsync(segment, [1], token);
        var replacement = Path.Combine(root.Path, "second-report.txt");
        var catalog = new DriveCatalog(root.Path) { Serial = static _ => 1, Files = (_, _) => [replacement] };
        var counts = new List<int>();
        await catalog.RefreshAsync([root.Path], false, () => counts.Add(DriveMatches(catalog).Count), token);
        await Assert.That(counts[0]).IsEqualTo(0);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(replacement);
        await Assert.That(catalog.Status).StartsWith(CompleteDriveLabel);
        await Assert.That(File.Exists(fallback)).IsTrue();
        var original = await File.ReadAllBytesAsync(primary, token);
        var retained = await File.ReadAllBytesAsync(segment, token);
        await Assert.That(original.AsSpan().SequenceEqual(checkpoint)).IsTrue();
        await Assert.That(retained.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1])).IsTrue();
    }

    /// <summary>Never bypasses a writer lease or creates additional persistent copies after a second failure.</summary>
    /// <param name="locked">Hold the primary lease instead of damaging both files.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task KeepsIndexInMemoryOnOpenFailure(bool locked)
    {
        using var root = new SessionRoot();
        var primary = Path.Combine(root.Path, SharedCacheName);
        var fallback = Path.Combine(root.Path, RecoveryCacheName);
        var token = CancellationToken.None;
        await File.WriteAllBytesAsync(primary, [1], token);
        if (!locked)
        {
            await File.WriteAllBytesAsync(fallback, [1], token);
        }

        await using var lease = locked ? File.Open($"{primary}.lock", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None) : null;
        var catalog = NewCatalog(root.Path);
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);
        await Assert.That(catalog.Status).StartsWith(PartialLabel);
        await Assert.That(DriveMatches(catalog)[0].Target).IsEqualTo(Path.Combine(root.Path, ReportName));
        await Assert.That(Directory.GetFiles(root.Path, "*.dbrx").Length).IsEqualTo(locked ? 1 : SharedVolumes);
    }

    /// <summary>Supplies a stable identity and one deterministic result per fixture volume.</summary>
    /// <param name="directory">Private search directory.</param>
    /// <returns>Catalog with synthetic volume discovery.</returns>
    private static DriveCatalog NewCatalog(string directory) =>
        new(directory) { Serial = static _ => 1, Files = static (path, _) => [Path.Combine(path, ReportName)] };
}
