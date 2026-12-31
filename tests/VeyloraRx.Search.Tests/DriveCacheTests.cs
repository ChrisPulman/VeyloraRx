// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ReactiveDB;
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies real durable drive cache generations and cancellation boundaries.</summary>
public sealed class DriveCacheTests
{
    /// <summary>The second page marker and expected page count.</summary>
    private const byte Second = 2;

    /// <summary>Native converter metadata reused across codec assertions.</summary>
    private static readonly JsonTypeInfo<DriveCacheRow[]> Metadata = JsonMetadataServices.CreateValueInfo<DriveCacheRow[]>(
        new() { TypeInfoResolver = JsonTypeInfoResolver.Combine() },
        new DriveCacheCodec());

    /// <summary>Rejects missing pages and malformed headers without publishing a partial generation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsTornGenerations() =>
        WithFileAsync(static async path =>
        {
            await using (var database = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        const int Version = DriveCache.FormatVersion;
                        byte[][] one = [BitConverter.GetBytes(1)];
                        DriveCacheRow[] invalid =
                        [
                            new(@"C:\", Version, []),
                            new(@"D:\", Version, [[1]]),
                            new(@"E:\", Version, [BitConverter.GetBytes(-1)]),
                            new(@"F:\", Version, one),
                            new(@"G:\", Version, one),
                            new(DriveCache.PageKey(@"G:\", 0), 0, [[1]]),
                            new(@"H:\", Version, one),
                            new(DriveCache.PageKey(@"H:\", 0), Version, []),
                        ];
                        _ = await transaction.Create(DriveCache.Definition).InsertAsync(invalid, token);
                    },
                    CancellationToken.None);
            }

            await using var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            foreach (var drive in "CDEFGH")
            {
                var root = $@"{drive}:\";
                await Assert.That(() => cache.ReadGeneration(root)).Throws<InvalidDataException>();
                await cache.ReplaceAsync(root, [[1]], CancellationToken.None);
                await Assert.That(cache.ReadGeneration(root).Pages[0][0]).IsEqualTo((byte)1);
            }
        });

    /// <summary>Migrates a legacy row, retains unchanged buffers, and removes stale keys on shrink.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MigratesAndShrinks() =>
        WithFileAsync(static async path =>
        {
            const string Root = @"C:\";
            await using (var database = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(DriveCache.Definition).InsertAsync([new(Root, DriveCache.LegacyVersion, [[1], [Second]])], token);
                    },
                    CancellationToken.None);
            }

            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await Assert.That(cache.ReadGeneration(Root).Pages[1][0]).IsEqualTo(Second);
                await cache.ReplaceAsync(Root, [[1], [1]], CancellationToken.None);
                var first = cache.ReadGeneration(Root).Pages[0];
                await cache.ReplaceAsync(Root, [[1], [Second]], CancellationToken.None);
                await Assert.That(ReferenceEquals(first, cache.ReadGeneration(Root).Pages[0])).IsTrue();
                await cache.ReplaceAsync(Root, [[1]], CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None);
            var rows = reopened.Current.Open(DriveCache.Definition).Current.Rows;
            await Assert.That(rows.Count).IsEqualTo((int)Second);
            await Assert.That(rows.ContainsKey(DriveCache.PageKey(Root, 1))).IsFalse();
            await Assert.That(rows[DriveCache.PageKey(Root, 0)].Pages[0][0]).IsEqualTo((byte)1);
        });

    /// <summary>Checks ordered restart recovery, independent roots and replacement without stale pages.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PersistsCompleteGenerations() =>
        WithFileAsync(static async path =>
        {
            byte[] first = [1];
            byte[] second = [Second];
            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await Assert.That(Snapshot(cache.Read("C:\\")).Length).IsEqualTo(0);
                await cache.ReplaceAsync("C:\\", [first, second], CancellationToken.None);
                first[0] = 0;
                var read = Snapshot(cache.Read("c:\\"));
                await Assert.That(read.Length).IsEqualTo((int)Second);
                await Assert.That(read[0][0]).IsEqualTo((byte)1);
                read[0][0] = 0;
                await Assert.That(Snapshot(cache.Read("C:\\"))[0][0]).IsEqualTo((byte)1);
                await cache.ReplaceAsync("D:\\", [second], CancellationToken.None);
                await Assert.That(Snapshot(cache.Read("E:\\")).Length).IsEqualTo(0);
            }

            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                var read = Snapshot(cache.Read("C:\\"));
                await Assert.That(read.Length).IsEqualTo((int)Second);
                await Assert.That(read[0][0]).IsEqualTo((byte)1);
                await Assert.That(read[1][0]).IsEqualTo(Second);
                await cache.ReplaceAsync("C:\\", [second], CancellationToken.None);
                await Assert.That(Snapshot(cache.Read("C:\\")).Length).IsEqualTo(1);
            }

            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await Assert.That(Snapshot(cache.Read("C:\\"))[0][0]).IsEqualTo(Second);
                await Assert.That(Snapshot(cache.Read("D:\\"))[0][0]).IsEqualTo(Second);
                await cache.ReplaceAsync("C:\\", [], CancellationToken.None);
            }

            await using var finalCache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(Snapshot(finalCache.Read("C:\\")).Length).IsEqualTo(0);
            await Assert.That(Snapshot(finalCache.Read("D:\\")).Length).IsEqualTo(1);
        });

    /// <summary>Verifies the immutable path shares buffers while retaining an independent page list.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SharedPagesRoundTrip() =>
        WithFileAsync(static async path =>
        {
            const string Root = @"C:\";
            var original = DrivePage.Create([@"C:\Files\example.txt"]);
            DrivePage[] pages = [original];
            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await cache.ReplacePagesAsync(Root, pages, CancellationToken.None);
                var identical = DrivePage.Create([@"C:\Files\example.txt"]);
                await cache.ReplacePagesAsync(Root, [identical], CancellationToken.None);
                await Assert.That(Snapshot(cache.ReadPages(Root))[0]).IsSameReferenceAs(original.Data);
                pages[0] = DrivePage.Create([@"C:\other.txt"]);
                await Assert.That(Snapshot(cache.ReadPages(Root))[0]).IsSameReferenceAs(original.Data);
                await Assert.That(async () => await cache.ReplacePagesAsync(Root, pages, new(true))).Throws<OperationCanceledException>();
                await Assert.That(async () => await cache.ReplacePagesAsync(Root, [null!], CancellationToken.None)).Throws<ArgumentNullException>();
                await Assert.That(async () => await cache.ReplacePagesAsync(Root, [original, null!], CancellationToken.None)).Throws<ArgumentNullException>();
            }

            await using var reopened = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(Snapshot(reopened.ReadPages(Root))[0].AsSpan().SequenceEqual(original.Data)).IsTrue();
        });

    /// <summary>Checks that interrupted enumeration never publishes a partial replacement.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancellationPreservesCommittedGeneration() =>
        WithFileAsync(static async path =>
        {
            await using var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await cache.ReplaceAsync("C:\\", [[1]], CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", CancelPages(cancellation), cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", [], new(true))).Throws<OperationCanceledException>();
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", ThrowPages(), CancellationToken.None)).Throws<IOException>();
            await Assert.That(Snapshot(cache.Read("C:\\"))[0][0]).IsEqualTo((byte)1);
        });

    /// <summary>Checks contract validation and idempotent disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidRequests() =>
        WithFileAsync(static async path =>
        {
            var cache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", null!, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", [null!], CancellationToken.None)).Throws<ArgumentNullException>();
            await cache.DisposeAsync();
            await cache.DisposeAsync();
            await Assert.That(() => Snapshot(cache.Read("C:\\"))).Throws<ObjectDisposedException>();
            await Assert.That(async () => await cache.ReplaceAsync("C:\\", [], CancellationToken.None)).Throws<ObjectDisposedException>();
            await Assert.That(async () => await DriveCache.OpenAsync(path, new(true))).Throws<OperationCanceledException>();
        });

    /// <summary>Checks that unsupported packed formats are ignored and can be replaced.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IgnoresIncompatibleFormat() =>
        WithFileAsync(static async path =>
        {
            await using (var database = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE unrelated (id INTEGER)", CancellationToken.None);
            }

            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await Assert.That(Snapshot(cache.Read("C:\\")).Length).IsEqualTo(0);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, DriveCache.Schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(DriveCache.Definition).InsertAsync([new("C:\\", 0, [[1]])], token);
                    },
                    CancellationToken.None);
            }

            await using var finalCache = await DriveCache.OpenAsync(path, CancellationToken.None);
            await Assert.That(Snapshot(finalCache.Read("C:\\")).Length).IsEqualTo(0);
            await finalCache.ReplaceAsync("C:\\", [[Second]], CancellationToken.None);
            await Assert.That(Snapshot(finalCache.Read("C:\\"))[0][0]).IsEqualTo(Second);
        });

    /// <summary>Checks that incompressible and compressed pages coexist without loss.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompactDrivePages()
    {
        const int Length = 4096;
        var random = new byte[Length];
        System.Security.Cryptography.RandomNumberGenerator.Fill(random);
        var zeros = new byte[Length];
        var json = JsonSerializer.Serialize([new("C", 1, [zeros, random])], Metadata);
        await Assert.That(json.Length).IsLessThan(Length * Second);
        var pages = JsonSerializer.Deserialize(json, Metadata)![0].Pages;
        await Assert.That(pages[0].AsSpan().SequenceEqual(zeros)).IsTrue();
        await Assert.That(pages[1].AsSpan().SequenceEqual(random)).IsTrue();
        var start = json.IndexOf("[4096,\"", StringComparison.Ordinal) + "[4096,\"".Length;
        var escaped = json.Insert(start, $"\\u{(int)json[start]:X4}").Remove(start + "\\u0000".Length, 1);
        await Assert.That(JsonSerializer.Deserialize(escaped, Metadata)![0].Pages[0].AsSpan().SequenceEqual(zeros)).IsTrue();
        var invalid = json.Replace("[4096,", "[4097,", StringComparison.Ordinal);
        await Assert.That(() => JsonSerializer.Deserialize(invalid, Metadata)).Throws<JsonException>();
    }

    /// <summary>Checks converter validation for structurally invalid payloads.</summary>
    /// <param name="json">Invalid compact row payload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("[[\"C:\\\\\",1]]")]
    [Arguments("[[null,1,[]]]")]
    [Arguments("[[\"C\",99999999999,[]]]")]
    [Arguments("[[\"C\",1,[\"invalid!\"]]]")]
    [Arguments("[[\"C\",1,[],2]]")]
    [Arguments("[[\"C\",1,[[99999999999,\"AQ==\"]]]]")]
    [Arguments("[[\"C\",1,[[1,\"AQ==\"]]]]")]
    [Arguments("[[\"C\",1,[[16777217,\"AQ==\"]]]]")]
    [Arguments("[[\"C\",1,[[1024,\"invalid!\"]]]]")]
    [Arguments("[[\"C\",1,[[1024,\"AQ==\"]]]]")]
    public async Task RejectsMalformedRows(string json) =>
        await Assert.That(() => JsonSerializer.Deserialize(json, Metadata)).Throws<JsonException>();

    /// <summary>Rejects an interrupted cache payload even with a non-final reader.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TruncatedTable()
    {
        static void Decode()
        {
            var input = new Utf8JsonReader("["u8, false, default);
            _ = input.Read();
            _ = new DriveCacheCodec().Read(ref input, typeof(DriveCacheRow[]), Metadata.Options);
        }

        await Assert.That(Decode).Throws<JsonException>();
    }

    /// <summary>Checks empty table serialization without generated metadata.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EncodesEmptyTable()
    {
        await Assert.That(JsonSerializer.Serialize(Array.Empty<DriveCacheRow>(), Metadata)).IsEqualTo("[]");
        await Assert.That(JsonSerializer.Deserialize("[]", Metadata)!.Length).IsEqualTo(0);
    }

    /// <summary>Checks a full drive-sized row against actual durable storage and recovery limits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PersistsDriveSizedGeneration()
    {
        const int pageSize = 1_048_576;
        const int pageCount = 48;
        await WithFileAsync(static async path =>
        {
            var page = new byte[pageSize];
            page[0] = 1;
            page[pageSize - 1] = Second;
            var pages = new byte[pageCount][];
            Array.Fill(pages, page);
            await using (var cache = await DriveCache.OpenAsync(path, CancellationToken.None))
            {
                await cache.ReplaceAsync("C:\\", pages, CancellationToken.None);
            }

            await using var finalCache = await DriveCache.OpenAsync(path, CancellationToken.None);
            var read = Snapshot(finalCache.ReadPages("C:\\"));
            await Assert.That(read.Length).IsEqualTo(pageCount);
            await Assert.That(read[pageCount - 1].Length).IsEqualTo(pageSize);
            await Assert.That(read[pageCount - 1][pageSize - 1]).IsEqualTo(Second);
        });
    }

    /// <summary>Checks that malformed database framing propagates to the caller for scan fallback.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsCorruptDatabase() =>
        WithFileAsync(static async path =>
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, [1]);
            await Assert.That(async () => await DriveCache.OpenAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
        });

    /// <summary>Yields one page before cancellation interrupts generation assembly.</summary>
    /// <param name="cancellation">Cancellation owner.</param>
    /// <returns>Interrupted packed pages.</returns>
    private static IEnumerable<byte[]> CancelPages(CancellationTokenSource cancellation)
    {
        yield return [Second];
        cancellation.Cancel();
        yield return [Second];
    }

    /// <summary>Simulates a scan failing during page generation.</summary>
    /// <returns>Incomplete page sequence.</returns>
    /// <exception cref="IOException">The simulated scan fails.</exception>
    private static IEnumerable<byte[]> ThrowPages()
    {
        yield return [Second];
        throw new IOException("Scan failed.");
    }

    /// <summary>Owns and cleans a dedicated database directory including ReactiveDB sidecars.</summary>
    /// <param name="test">Test body using the cache file.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Func<string, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            await test(Path.Combine(directory, "cache.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Materializes packed page enumeration for assertions without LINQ.</summary>
    /// <param name="pages">Ordered pages.</param>
    /// <returns>The materialized pages.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[][] Snapshot(IEnumerable<byte[]> pages) => [.. pages];
}
