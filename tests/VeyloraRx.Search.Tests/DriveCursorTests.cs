// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ReactiveDB;
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies durable pairing of NTFS journal positions and drive pages.</summary>
public sealed class DriveCursorTests
{
    /// <summary>Primary volume identity.</summary>
    private const string FirstRoot = @"C:\12345678";

    /// <summary>Independent volume identity.</summary>
    private const string OtherRoot = @"D:\87654321";

    /// <summary>First committed resume position.</summary>
    private static readonly (long JournalId, long Next) Initial = (7, 10);

    /// <summary>Position after journal replay.</summary>
    private static readonly (long JournalId, long Next) Advanced = (7, 20);

    /// <summary>Native converter metadata.</summary>
    private static readonly JsonTypeInfo<DriveCacheRow[]> Metadata = JsonMetadataServices.CreateValueInfo<DriveCacheRow[]>(
        new() { TypeInfoResolver = JsonTypeInfoResolver.Combine() },
        new DriveCacheCodec());

    /// <summary>Replaces an unreadable generation and its orphan pages without touching a shared prefix.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RepairsTornGeneration() =>
        WithFileAsync(static async path =>
        {
            const string Neighbor = $"{FirstRoot}1";
            const int Stale = 9;
            const int Pair = 2;
            var replacement = DrivePage.Create([@"C:\recovered.txt"]);
            await using (var database = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        const int Format = DriveCache.FormatVersion;
                        DriveCacheRow[] seed =
                        [
                            new(FirstRoot, Format, [BitConverter.GetBytes(Pair)]) { Cursor = Initial },
                            new(DriveCache.PageKey(FirstRoot, 0), Format, [[0]]),
                            new(DriveCache.PageKey(FirstRoot, Stale), Format, [[0]]),
                            new(Neighbor, Format, [BitConverter.GetBytes(1)]) { Cursor = Initial },
                            new(DriveCache.PageKey(Neighbor, 0), Format, [[1]]),
                        ];
                        _ = await transaction.Create(DriveCache.Definition).InsertAsync(seed, token);
                    },
                    CancellationToken.None);
            }

            await using var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(() => cache.ReadGeneration(FirstRoot)).Throws<InvalidDataException>();
            await Assert.That(async () => await cache.ReplacePagesAsync(FirstRoot, [replacement], Advanced, new(true))).Throws<OperationCanceledException>();
            await Assert.That(() => cache.ReadGeneration(FirstRoot)).Throws<InvalidDataException>();
            await cache.ReplacePagesAsync(FirstRoot, [replacement], Advanced, CancellationToken.None);
            var copy = Capture(path, "repair");
            await using (var reopened = await DriveCache.OpenAsync(copy, CancellationToken.None))
            {
                var recovered = reopened.ReadGeneration(FirstRoot);
                await Assert.That(recovered.Cursor == Advanced).IsTrue();
                await Assert.That(recovered.Pages.Count).IsEqualTo(1);
                await Assert.That(recovered.Pages[0].AsSpan().SequenceEqual(replacement.Data)).IsTrue();
                await Assert.That(reopened.ReadGeneration(Neighbor).Cursor == Initial).IsTrue();
                await Assert.That(reopened.ReadGeneration(Neighbor).Pages[0][0]).IsEqualTo((byte)1);
            }

            await using var check = await DatabaseFile.OpenAsync(copy, DriveCache.Schema, CancellationToken.None);
            await Assert.That(check.Current.Open(DriveCache.Definition).Current.Rows.ContainsKey(DriveCache.PageKey(FirstRoot, Stale))).IsFalse();
        });

    /// <summary>Replays committed segments before and after a shrinking update without a clean shutdown.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoversIncrementalSegments() =>
        WithFileAsync(static async path =>
        {
            var first = DrivePage.Create([@"C:\first.txt"]);
            var last = DrivePage.Create([@"C:\last.txt"]);
            var replacement = DrivePage.Create([@"C:\replacement.txt"]);
            await using var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await cache.ReplacePagesAsync(FirstRoot, [first, last], Initial, CancellationToken.None);
            await cache.ReplacePagesAsync(OtherRoot, [last], Initial, CancellationToken.None);
            var before = Capture(path, "before");
            await cache.ReplacePagesAsync(FirstRoot, [replacement], Advanced, CancellationToken.None);
            var after = Capture(path, "after");
            await using var previous = await DriveCache.OpenAsync(before, CancellationToken.None);
            await using var recovered = await DriveCache.OpenAsync(after, CancellationToken.None);
            var older = previous.ReadGeneration(FirstRoot);
            var newer = recovered.ReadGeneration(FirstRoot);
            const int Pair = 2;
            await Assert.That(older.Pages.Count).IsEqualTo(Pair);
            await Assert.That(older.Cursor == Initial).IsTrue();
            await Assert.That(older.Pages[1].AsSpan().SequenceEqual(last.Data)).IsTrue();
            await Assert.That(newer.Pages.Count).IsEqualTo(1);
            await Assert.That(newer.Cursor == Advanced).IsTrue();
            await Assert.That(newer.Pages[0].AsSpan().SequenceEqual(replacement.Data)).IsTrue();
            await Assert.That(recovered.ReadGeneration(OtherRoot).Pages[0].AsSpan().SequenceEqual(last.Data)).IsTrue();
        });

    /// <summary>Reopening returns the committed cursor and pages while preserving other roots.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReopensAtomicDriveGeneration() =>
        WithFileAsync(static async path =>
        {
            var original = DrivePage.Create([@"C:\files\first.txt"]);
            var replacement = DrivePage.Create([@"C:\files\next.txt"]);
            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                var missing = cache.ReadGeneration(FirstRoot);
                await Assert.That(missing.Pages.Count).IsEqualTo(0);
                await Assert.That(missing.Cursor).IsNull();
                await cache.ReplacePagesAsync(FirstRoot, [original], Initial, CancellationToken.None);
                await cache.ReplacePagesAsync(OtherRoot, [original], Advanced, CancellationToken.None);
                await cache.ReplacePagesAsync(FirstRoot, [replacement], Initial, CancellationToken.None);
                await Assert.That(cache.ReadGeneration(FirstRoot).Pages[0].AsSpan().SequenceEqual(replacement.Data)).IsTrue();
                await cache.ReplacePagesAsync(FirstRoot, [replacement], (long.MinValue, Initial.Next), CancellationToken.None);
                await Assert.That(cache.ReadGeneration(FirstRoot).Cursor == (long.MinValue, Initial.Next)).IsTrue();
                await cache.ReplacePagesAsync(FirstRoot, [replacement], Advanced, CancellationToken.None);
            }

            await using var reopened = await DriveCache.OpenAsync(path, CancellationToken.None);
            var first = reopened.ReadGeneration(FirstRoot);
            var other = reopened.ReadGeneration(OtherRoot);
            await Assert.That(first.Cursor == Advanced).IsTrue();
            await Assert.That(first.Pages[0].AsSpan().SequenceEqual(replacement.Data)).IsTrue();
            await Assert.That(other.Cursor == Advanced).IsTrue();
            await Assert.That(other.Pages[0].AsSpan().SequenceEqual(original.Data)).IsTrue();
        });

    /// <summary>Checks header-only replay across reopens and the shared periodic compaction boundary.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BoundsCursorOnlySegments() =>
        WithFileAsync(static async path =>
        {
            const int FirstUpdate = 3;
            const int Boundary = 8;
            var page = DrivePage.Create([@"C:\files\same.txt"]);
            var neighbor = DrivePage.Create([@"D:\files\other.txt"]);
            await using (var initial = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await initial.ReplacePagesAsync(FirstRoot, [page], Initial, CancellationToken.None);
                await initial.ReplacePagesAsync(OtherRoot, [neighbor], Advanced, CancellationToken.None);
            }

            var original = await File.ReadAllBytesAsync(path);
            var prior = Initial;
            for (var version = FirstUpdate; version <= Boundary; version++)
            {
                await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
                {
                    await Assert.That(cache.ReadGeneration(FirstRoot).Cursor == prior).IsTrue();
                    prior.Next++;
                    await cache.ReplacePagesAsync(FirstRoot, [page], prior, CancellationToken.None);
                }

                var current = await File.ReadAllBytesAsync(path);
                await Assert.That(current.AsSpan().SequenceEqual(original)).IsEqualTo(version < Boundary);
            }

            await using var reopened = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(reopened.ReadGeneration(FirstRoot).Cursor == prior).IsTrue();
            await Assert.That(reopened.ReadGeneration(OtherRoot).Cursor == Advanced).IsTrue();
            await Assert.That(reopened.ReadGeneration(OtherRoot).Pages[0].AsSpan().SequenceEqual(neighbor.Data)).IsTrue();
        });

    /// <summary>Unchanged pages still commit an advancing cursor, and ordinary scans clear it.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AdvancesCursorWithUnchangedPages() =>
        WithFileAsync(static async path =>
        {
            var page = DrivePage.Create([@"C:\files\same.txt"]);
            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await cache.ReplacePagesAsync(FirstRoot, [page], Initial, CancellationToken.None);
                await cache.ReplacePagesAsync(FirstRoot, [page], Initial, CancellationToken.None);
                await cache.ReplacePagesAsync(FirstRoot, [page], Advanced, CancellationToken.None);
                await Assert.That(cache.ReadGeneration(FirstRoot).Cursor == Advanced).IsTrue();
            }

            await using var reopened = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(reopened.ReadGeneration(FirstRoot).Cursor == Advanced).IsTrue();
            await reopened.ReplacePagesAsync(FirstRoot, [page], CancellationToken.None);
            await Assert.That(reopened.ReadGeneration(FirstRoot).Cursor).IsNull();
            await reopened.ReplacePagesAsync(FirstRoot, [page], Initial, CancellationToken.None);
            await reopened.ReplaceAsync(FirstRoot, [page.Data], CancellationToken.None);
            await Assert.That(reopened.ReadGeneration(FirstRoot).Cursor).IsNull();
        });

    /// <summary>Failed requests retain both committed components.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancellationPreservesCursorAndPages() =>
        WithFileAsync(static async path =>
        {
            var page = DrivePage.Create([@"C:\files\kept.txt"]);
            var replacement = DrivePage.Create([@"C:\files\uncommitted.txt"]);
            await using var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await cache.ReplacePagesAsync(FirstRoot, [page], Initial, CancellationToken.None);
            await Assert.That(async () => await cache.ReplacePagesAsync(FirstRoot, [replacement], Advanced, new(true))).Throws<OperationCanceledException>();
            await Assert.That(async () => await cache.ReplacePagesAsync(FirstRoot, [replacement], (1, -1), CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            var generation = cache.ReadGeneration(FirstRoot);
            await Assert.That(generation.Cursor == Initial).IsTrue();
            await Assert.That(generation.Pages[0]).IsSameReferenceAs(page.Data);
        });

    /// <summary>The converter accepts legacy rows and complete journal pairs.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsLegacyAndJournalRows()
    {
        const string Legacy = "[[\"C\",1,[]]]";
        const string Current = "[[\"C\",1,[],[7,10]]]";
        var legacy = JsonSerializer.Deserialize(Legacy, Metadata)!;
        var current = JsonSerializer.Deserialize(Current, Metadata)!;
        await Assert.That(JsonSerializer.Serialize(legacy, Metadata)).IsEqualTo(Legacy);
        await Assert.That(JsonSerializer.Serialize(current, Metadata)).IsEqualTo(Current);
    }

    /// <summary>Rejects incomplete, out of range and negative journal positions.</summary>
    /// <param name="json">Malformed row.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("[[\"C\",1,[],[9223372036854775808,10]]]")]
    [Arguments("[[\"C\",1,[],[7,9223372036854775808]]]")]
    [Arguments("[[\"C\",1,[],[7,-1]]]")]
    [Arguments("[[\"C\",1,[],[7]]]")]
    [Arguments("[[\"C\",1,[],[7,10,11]]]")]
    [Arguments("[[\"C\",1,[],[null,10]]]")]
    [Arguments("[[\"C\",1,[],[7,null]]]")]
    public async Task RejectsInvalidCursorRows(string json) =>
        await Assert.That(() => JsonSerializer.Deserialize(json, Metadata)).Throws<JsonException>();

    /// <summary>Copies the fixture and committed journal while the writer is idle.</summary>
    /// <param name="source">Open cache.</param>
    /// <param name="name">Private recovery directory.</param>
    /// <returns>Path of the recovery copy.</returns>
    private static string Capture(string source, string name)
    {
        var target = Path.Combine(Path.GetDirectoryName(source)!, name, Path.GetFileName(source));
        var journal = Directory.CreateDirectory($"{target}.wal");
        File.Copy(source, target);
        foreach (var segment in Directory.EnumerateFiles($"{source}.wal"))
        {
            File.Copy(segment, Path.Combine(journal.FullName, Path.GetFileName(segment)));
        }

        return target;
    }

    /// <summary>Owns and cleans one dedicated database directory.</summary>
    /// <param name="test">Test body.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Func<string, Task> test)
    {
        var directory = Directory.CreateTempSubdirectory("VeyloraRxCursor-");
        try
        {
            await test(Path.Combine(directory.FullName, "cache.dbrx"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
