// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using ReactiveDB;

namespace VeyloraRx.Search;

/// <summary>Persists complete drive generations in a Native AOT compatible ReactiveDB file.</summary>
/// <remarks>Call synchronously from the drive indexing worker. A cache has one owner.</remarks>
[System.Diagnostics.DebuggerDisplay("Version = {_database.Current.Version}")]
public sealed class DriveCache : IAsyncDisposable
{
    /// <summary>The packed page format understood by this application.</summary>
    internal const int FormatVersion = 2;

    /// <summary>Previous single-row layout, read until the next change.</summary>
    internal const int LegacyVersion = 1;

    /// <summary>Primary key binding for complete drive generations.</summary>
    internal static readonly TableDefinition<string, DriveCacheRow> Definition = new("drive_cache", static row => row.Root);

    /// <summary>Source-generated persistence contracts.</summary>
    internal static readonly DatabaseSchema Schema = new DatabaseSchema().Register(
        Definition,
        JsonMetadataServices.CreateValueInfo<DriveCacheRow[]>(new() { TypeInfoResolver = JsonTypeInfoResolver.Combine() }, new DriveCacheCodec()));

    /// <summary>Durable catalog and exclusive file ownership.</summary>
    private readonly DatabaseFile _database;

    /// <summary>Whether file ownership has been released.</summary>
    private int _disposed;

    /// <summary>Whether a page change or a periodic cursor boundary requires compaction on close.</summary>
    private bool _checkpointDue;

    /// <summary>Initializes a new instance of the <see cref="DriveCache"/> class.</summary>
    /// <param name="database">The exclusively owned durable catalog.</param>
    private DriveCache(DatabaseFile database) => _database = database;

    /// <summary>Opens a persistent cache, creating its directory if necessary.</summary>
    /// <param name="path">The persistent .dbrx cache path.</param>
    /// <param name="cancellationToken">Cancels opening and recovery.</param>
    /// <returns>The exclusively owned cache.</returns>
    public static async ValueTask<DriveCache> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        return new(await DatabaseFile.OpenAsync(fullPath, Schema, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Reads a complete generation in packed page order.</summary>
    /// <param name="root">Drive root.</param>
    /// <returns>Independent packed page arrays, or no pages for an absent or incompatible generation.</returns>
    public IEnumerable<byte[]> Read(string root)
    {
        foreach (var page in ReadPages(root))
        {
            yield return (byte[])page.Clone();
        }
    }

    /// <summary>Reads immutable cache-owned page buffers without copying.</summary>
    /// <param name="root">Drive root.</param>
    /// <returns>Ordered cache-owned page arrays, or no pages for an absent or incompatible generation.</returns>
    /// <remarks>Consumers must never mutate these arrays. They remain valid after the cache is disposed.</remarks>
    public IEnumerable<byte[]> ReadPages(string root)
    {
        foreach (var page in ReadGeneration(root).Pages)
        {
            yield return page;
        }
    }

    /// <summary>Reads immutable pages and their journal cursor from a single database snapshot.</summary>
    /// <param name="root">Volume identity.</param>
    /// <returns>Cache-owned buffers and optional resume position. Callers must not mutate the buffers.</returns>
    /// <exception cref="InvalidDataException">The stored generation is incomplete.</exception>
    public (IReadOnlyList<byte[]> Pages, (long JournalId, long Next)? Cursor) ReadGeneration(string root)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var (row, damaged) = Lookup(_database.Current, NormalizeRoot(root));
        if (damaged)
        {
            throw new InvalidDataException("Incomplete drive cache generation.");
        }

        return row is null ? ([], null) : (row.Pages, row.Cursor);
    }

    /// <summary>Atomically replaces every page for one drive after consuming a complete generation.</summary>
    /// <param name="root">Drive root.</param>
    /// <param name="pages">Packed pages in order.</param>
    /// <param name="cancellationToken">Cancels before durable publication.</param>
    /// <returns>Completion of durable generation publication.</returns>
    public ValueTask ReplaceAsync(string root, IEnumerable<byte[]> pages, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(pages);
        cancellationToken.ThrowIfCancellationRequested();
        var key = NormalizeRoot(root);
        var copies = new List<byte[]>();
        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(page);
            copies.Add((byte[])page.Clone());
        }

        return CommitAsync(new(key, FormatVersion, copies.ToArray()), cancellationToken);
    }

    /// <summary>Persists a changed immutable generation without duplicating its packed payload.</summary>
    /// <param name="root">Drive root.</param>
    /// <param name="pages">Published pages whose buffers remain immutable for their lifetime.</param>
    /// <param name="cancellationToken">Cancels before durable publication.</param>
    /// <returns>Completion of the generation write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask ReplacePagesAsync(string root, DrivePage[] pages, CancellationToken cancellationToken) =>
        ReplacePagesAsync(root, pages, null, cancellationToken);

    /// <summary>Commits pages and their optional resume position in one transaction.</summary>
    /// <param name="root">Volume identity.</param>
    /// <param name="pages">Complete immutable page set.</param>
    /// <param name="cursor">Journal position covered by the complete index, or null for an unverified scan.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of the generation write.</returns>
    public ValueTask ReplacePagesAsync(string root, DrivePage[] pages, (long JournalId, long Next)? cursor, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(pages);
        cancellationToken.ThrowIfCancellationRequested();
        var key = NormalizeRoot(root);
        ArgumentOutOfRangeException.ThrowIfNegative(cursor.GetValueOrDefault().Next, nameof(cursor));
        var stored = Lookup(_database.Current, key).Row;
        if (stored is not null && Nullable.Equals(stored.Cursor, cursor) && Matches(stored.Pages, pages, cancellationToken))
        {
            return ValueTask.CompletedTask;
        }

        var buffers = Array.ConvertAll(pages, static page =>
        {
            ArgumentNullException.ThrowIfNull(page);
            return page.Data;
        });
        return CommitAsync(new(key, FormatVersion, buffers) { Cursor = cursor }, cancellationToken);
    }

    /// <summary>Releases exclusive ownership of the cache file.</summary>
    /// <returns>Completion of the file ownership release.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (_checkpointDue)
            {
                await _database.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            await _database.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Separates page keys from normalized file paths using an invalid path character.</summary>
    /// <param name="root">Normalized root.</param>
    /// <param name="ordinal">Zero-based page number.</param>
    /// <returns>Stable page key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string PageKey(string root, int ordinal) => string.Create(CultureInfo.InvariantCulture, $"{root}\0{ordinal}");

    /// <summary>Uses Windows path identity for root primary keys.</summary>
    /// <param name="root">Drive root.</param>
    /// <returns>Case-insensitive canonical root key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string NormalizeRoot(string root) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();

    /// <summary>Checks for the optional first generation without a throwing lookup.</summary>
    /// <param name="snapshot">A consistent catalog.</param>
    /// <returns>Whether the cache table exists.</returns>
    private static bool HasTable(DatabaseSnapshot snapshot)
    {
        foreach (var name in snapshot.Names)
        {
            if (name.Equals(Definition.Name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares the complete stored row, including pages outside the current display budget.</summary>
    /// <param name="stored">All persisted pages of the compatible row.</param>
    /// <param name="pages">Validated generation from the drive scanner.</param>
    /// <param name="token">Cancellation during large comparisons.</param>
    /// <returns>Whether a write would preserve the exact same generation.</returns>
    private static bool Matches(byte[][] stored, ReadOnlySpan<DrivePage> pages, CancellationToken token)
    {
        if (stored.Length != pages.Length)
        {
            return false;
        }

        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var page = pages[index];
            ArgumentNullException.ThrowIfNull(page);
            if (!stored[index].AsSpan().SequenceEqual(page.Data))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the header and every ordered page from the same immutable snapshot.</summary>
    /// <param name="snapshot">Committed database state.</param>
    /// <param name="key">Normalized root.</param>
    /// <returns>Complete generation or a cache miss, with damage reported separately to readers.</returns>
    private static (DriveCacheRow? Row, bool Damaged) Lookup(DatabaseSnapshot snapshot, string key)
    {
        if (!HasTable(snapshot))
        {
            return default;
        }

        var rows = snapshot.Open(Definition).Current.Rows;
        if (!rows.TryGetValue(key, out var row) || row.FormatVersion == LegacyVersion)
        {
            return (row, false);
        }

        if (row.FormatVersion != FormatVersion)
        {
            return default;
        }

        var count = PageCount(row, rows.Count);
        if (count < 0)
        {
            return (null, true);
        }

        var pages = new byte[count][];
        for (var i = 0; i < pages.Length; i++)
        {
            if (!rows.TryGetValue(PageKey(key, i), out var page) || page.FormatVersion != FormatVersion || page.Pages is not [var bytes])
            {
                return (null, true);
            }

            pages[i] = bytes;
        }

        return (new(key, FormatVersion, pages) { Cursor = row.Cursor }, false);
    }

    /// <summary>Checks the stored count before allocating the page list.</summary>
    /// <param name="row">Header row.</param>
    /// <param name="available">Total rows including the header.</param>
    /// <returns>Validated page count or negative one for malformed headers.</returns>
    private static int PageCount(DriveCacheRow row, int available) =>
        row.Pages is [{ Length: sizeof(int) } buffer] && (uint)BitConverter.ToInt32(buffer) < (uint)available
            ? BitConverter.ToInt32(buffer)
            : -1;

    /// <summary>Writes the header and changed pages, removing surplus ordinals in the same transaction.</summary>
    /// <param name="row">New immutable generation.</param>
    /// <param name="cancellationToken">Operation lifetime.</param>
    /// <returns>Durable commit completion.</returns>
    private async ValueTask CommitAsync(DriveCacheRow row, CancellationToken cancellationToken)
    {
        const int CheckpointInterval = 8;
        var pagesChanged = false;
        var version = await _database.WriteAsync(
            async (transaction, token) =>
            {
                var basis = transaction.Basis;
                var previous = Lookup(basis, row.Root).Row;
                var exists = HasTable(basis);
                var table = exists ? transaction.Open(Definition) : transaction.Create(Definition);
                if (exists && previous is null)
                {
                    // The header cannot tell us which ordinals survived. Only this drive owns the prefix.
                    var prefix = $"{row.Root}\0";
                    _ = await table.DeleteAsync(item => item.Root.StartsWith(prefix, StringComparison.Ordinal), token).ConfigureAwait(false);
                }

                var stored = previous is { FormatVersion: FormatVersion } ? previous.Pages : [];
                var count = row.Pages.Length;
                List<DriveCacheRow> changed = [new(row.Root, FormatVersion, [BitConverter.GetBytes(count)]) { Cursor = row.Cursor }];
                for (var i = 0; i < count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (i >= stored.Length || !stored[i].AsSpan().SequenceEqual(row.Pages[i]))
                    {
                        changed.Add(new(PageKey(row.Root, i), FormatVersion, [row.Pages[i]]));
                    }
                }

                if (count < stored.Length)
                {
                    var obsolete = new HashSet<string>(StringComparer.Ordinal);
                    for (var i = count; i < stored.Length; i++)
                    {
                        _ = obsolete.Add(PageKey(row.Root, i));
                    }

                    _ = await table.DeleteAsync(item => obsolete.Contains(item.Root), token).ConfigureAwait(false);
                }

                pagesChanged = previous is not { FormatVersion: FormatVersion } || count != stored.Length || changed.Count != 1;
                _ = await table.UpsertAsync(changed, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);

        // A durable header-only segment can be replayed without rewriting every drive on each close.
        if (pagesChanged || version % CheckpointInterval == 0)
        {
            _checkpointDue = true;
        }
    }
}
