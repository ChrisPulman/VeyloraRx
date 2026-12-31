// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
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
    internal const int FormatVersion = 1;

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

    /// <summary>Whether this handle appended generations that need compaction.</summary>
    private bool _modified;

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
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var key = NormalizeRoot(root);
        var snapshot = _database.Current;
        if (!HasTable(snapshot))
        {
            yield break;
        }

        var rows = snapshot.Open(Definition).Current.Rows;
        if (!rows.TryGetValue(key, out var row) || row.FormatVersion != FormatVersion)
        {
            yield break;
        }

        foreach (var page in row.Pages)
        {
            yield return page;
        }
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

    /// <summary>Persists an immutable index generation without duplicating its packed payload.</summary>
    /// <param name="root">Drive root.</param>
    /// <param name="pages">Published pages whose buffers remain immutable for their lifetime.</param>
    /// <param name="cancellationToken">Cancels before durable publication.</param>
    /// <returns>Completion of the generation write.</returns>
    public ValueTask ReplacePagesAsync(string root, DrivePage[] pages, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(pages);
        cancellationToken.ThrowIfCancellationRequested();
        var buffers = Array.ConvertAll(pages, static page =>
        {
            ArgumentNullException.ThrowIfNull(page);
            return page.Data;
        });
        return CommitAsync(new(NormalizeRoot(root), FormatVersion, buffers), cancellationToken);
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
            if (_modified)
            {
                await _database.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            await _database.DisposeAsync().ConfigureAwait(false);
        }
    }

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

    /// <summary>Commits a complete generation in one database transaction.</summary>
    /// <param name="row">Owned or immutable buffers.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The pending write.</returns>
    private async ValueTask CommitAsync(DriveCacheRow row, CancellationToken cancellationToken)
    {
        _ = await _database.WriteAsync(
            async (transaction, token) =>
            {
                var table = HasTable(transaction.Basis) ? transaction.Open(Definition) : transaction.Create(Definition);
                _ = await table.UpsertAsync([row], token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        _modified = true;
    }
}
