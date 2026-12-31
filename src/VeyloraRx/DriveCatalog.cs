// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Threading.Channels;
using VeyloraRx.Search;

namespace VeyloraRx;

/// <summary>Owns a bounded read-only search image. Only the background worker touches volumes and ReactiveDB.</summary>
[System.Diagnostics.DebuggerDisplay("{Status}")]
internal sealed partial class DriveCatalog
{
    /// <summary>Filenames packed in a single search page.</summary>
    private const int PageSize = 2048;

    /// <summary>Maximum filesystem results.</summary>
    private const int Limit = 60;

    /// <summary>Maximum packed bytes retained by the active generation.</summary>
    private const int DefaultBudget = 48 * 1024 * 1024;

    /// <summary>Serializes use of the shared scratch buffers across launcher and browser workers.</summary>
    private readonly Lock _rankingGate = new();

    /// <summary>Per-ranking-worker scratch names.</summary>
    private readonly List<string> _matches = [with(capacity: Limit)];

    /// <summary>Reused result builder.</summary>
    private readonly List<SearchResult> _ranked = [with(capacity: Limit)];

    /// <summary>Deduplicates cached and personal files.</summary>
    private readonly HashSet<string> _seen = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>User-local database directory.</summary>
    private readonly string _directory;

    /// <summary>Rebuild requests, including drive arrival and watch loss.</summary>
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Immutable pages read by the ranking worker.</summary>
    private DrivePage[] _pages = [];

    /// <summary>Changes since the current enumeration began.</summary>
    private DriveUpdates? _updates;

    /// <summary>Initializes a new instance of the <see cref="DriveCatalog"/> class.</summary>
    /// <param name="directory">Private cache directory.</param>
    internal DriveCatalog(string directory) => _directory = directory;

    /// <summary>Gets the root discovery strategy.</summary>
    internal Func<string[]> Roots { get; init; } = DriveScan.Roots;

    /// <summary>Gets the packed page budget, shared between connected drives.</summary>
    internal int Budget { get; init; } = DefaultBudget;

    /// <summary>Gets the background file provider.</summary>
    internal Func<string, CancellationToken, IEnumerable<string>> Files { get; init; } = DriveScan.Files;

    /// <summary>Gets the stable volume identity provider.</summary>
    internal Func<string, uint> Serial { get; init; } = ReadSerial;

    /// <summary>Gets current indexing progress.</summary>
    internal string Status { get; private set; } = "Reading connected drives…";

    /// <summary>Classifies optional provider failures.</summary>
    /// <param name="error">Provider failure.</param>
    /// <returns>Whether the remaining drives can proceed.</returns>
    internal static bool Recoverable(Exception error) => error is IOException or InvalidDataException or ArgumentException
        or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException;

    /// <summary>Returns a stable volume serial, or zero when persistence would be ambiguous.</summary>
    /// <param name="root">Root path.</param>
    /// <returns>Serial supplied by the filesystem.</returns>
    internal static uint ReadSerial(string root)
    {
        _ = NativeMethods.GetVolumeInformation(root, 0, 0, out var serial, 0, 0, 0, 0);
        return serial;
    }

    /// <summary>Requests one additional rebuild.</summary>
    internal void Request() => _ = _requests.Writer.TryWrite(true);

    /// <summary>Stops the request loop.</summary>
    internal void Stop() => _ = _requests.Writer.TryComplete();

    /// <summary>Loads cached images before reconciling the live volumes.</summary>
    /// <param name="changed">Lightweight publisher notification.</param>
    /// <param name="token">Desktop lifetime.</param>
    /// <returns>Background operation.</returns>
    internal async Task RunAsync(Action changed, CancellationToken token)
    {
        try
        {
            while (await _requests.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                _ = _requests.Reader.TryRead(out _);
                var roots = Roots();
                var previous = Interlocked.Exchange(ref _updates, new(roots, _directory, changed, Request));
                previous?.Dispose();
                await _updates.Ready.WaitAsync(token).ConfigureAwait(false);
                await RefreshAsync(roots, _updates.Partial, changed, token).ConfigureAwait(false);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _updates, null)?.Dispose();
        }
    }

    /// <summary>Combines the personal index, live changes and packed drive pages without disk access.</summary>
    /// <param name="term">Filename fragment.</param>
    /// <param name="local">Ranked personal files.</param>
    /// <param name="obsolete">Whether a newer query is pending.</param>
    /// <param name="token">Ranking lifetime.</param>
    /// <returns>Bounded results.</returns>
    internal IReadOnlyList<SearchResult> Search(string term, IReadOnlyList<SearchResult> local, Func<bool> obsolete, CancellationToken token)
    {
        lock (_rankingGate)
        {
            if (term.Length == 0)
            {
                return local;
            }

            var live = Volatile.Read(ref _updates);
            var matches = _matches;
            var results = _ranked;
            var seen = _seen;
            matches.Clear();
            results.Clear();
            seen.Clear();
            live?.Find(term, matches, Limit);
            foreach (var path in matches)
            {
                _ = seen.Add(path);
                results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
            }

            AddLocal(local, live);
            foreach (var page in Volatile.Read(ref _pages))
            {
                token.ThrowIfCancellationRequested();
                if (results.Count == Limit || obsolete())
                {
                    break;
                }

                Append(page, term, live, matches, seen, results);
            }

            return [.. results];
        }
    }

    /// <summary>Combines validated pages with a cold enumeration per volume.</summary>
    /// <param name="roots">Connected roots.</param>
    /// <param name="partial">Whether a provider was unavailable.</param>
    /// <param name="changed">Publisher callback.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Completion.</returns>
    internal async Task RefreshAsync(string[] roots, bool partial, Action changed, CancellationToken token)
    {
        var budget = Budget / Math.Max(1, roots.Length);
        var volumes = new Dictionary<string, DrivePage[]>(StringComparer.OrdinalIgnoreCase);
        var paths = Identities(roots, token);
        DriveCache? cache = null;

        try
        {
            if (paths.Count > 0)
            {
                try
                {
                    cache = await DriveCache.OpenAsync(Path.Combine(_directory, "Files.dbrx"), token).ConfigureAwait(false);
                    foreach (var (root, key) in paths)
                    {
                        volumes[root] = Restore(cache, key, root, budget, token);
                    }
                }
                catch (Exception error) when (Recoverable(error))
                {
                    partial = true;
                    paths.Clear();
                }
            }

            Publish(volumes, "Refreshing", changed);
            foreach (var root in roots)
            {
                try
                {
                    _ = volumes.TryGetValue(root, out var old);
                    var pages = Scan(root, budget, volumes, changed, ref partial, token);
                    volumes[root] = pages;
                    Publish(volumes, "Indexing", changed);
                    if (cache is not null && paths.TryGetValue(root, out var key) && !Same(old!, pages))
                    {
                        partial |= !await PersistAsync(cache, key, pages, token).ConfigureAwait(false);
                    }
                }
                catch (Exception error) when (Recoverable(error))
                {
                    partial = true;
                }
            }
        }
        catch (Exception error)
        {
            _ = await CloseAsync(cache).ConfigureAwait(false);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        }

        partial |= !await CloseAsync(cache).ConfigureAwait(false);
        Publish(volumes, partial ? "Partial index" : "Drive index", changed);
    }

    /// <summary>Checkpoints and releases the shared database without dropping published pages.</summary>
    /// <param name="cache">Optional shared database.</param>
    /// <returns>Whether persistence completed.</returns>
    private static async Task<bool> CloseAsync(DriveCache? cache)
    {
        try
        {
            if (cache is not null)
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception error) when (Recoverable(error))
        {
            return false;
        }
    }

    /// <summary>Checks persistent bytes and enforces the same budget on warm start.</summary>
    /// <param name="cache">Shared database.</param>
    /// <param name="key">Volume identity.</param>
    /// <param name="root">Drive root.</param>
    /// <param name="budget">Maximum retained bytes.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Validated page set.</returns>
    private static DrivePage[] Restore(DriveCache cache, string key, string root, int budget, CancellationToken token)
    {
        var pages = new List<DrivePage>();
        foreach (var data in cache.ReadPages(key))
        {
            token.ThrowIfCancellationRequested();
            if (data.Length > budget)
            {
                break;
            }

            budget -= data.Length;
            pages.Add(DrivePage.Load(data, root));
        }

        return [.. pages];
    }

    /// <summary>Commits one complete generation per volume.</summary>
    /// <param name="cache">Shared database.</param>
    /// <param name="root">Drive root.</param>
    /// <param name="pages">Complete packed generation.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Commit and checkpoint completion.</returns>
    private static async Task<bool> PersistAsync(DriveCache cache, string root, DrivePage[] pages, CancellationToken token)
    {
        try
        {
            await cache.ReplacePagesAsync(root, pages, token).ConfigureAwait(false);

            return true;
        }
        catch (Exception error) when (Recoverable(error))
        {
            return false;
        }
    }

    /// <summary>Checks for a byte-identical inventory to avoid redundant database writes.</summary>
    /// <param name="previous">Cached image.</param>
    /// <param name="pages">Freshly packed entries.</param>
    /// <returns>Whether every byte matches.</returns>
    private static bool Same(DrivePage[] previous, DrivePage[] pages)
    {
        if (previous.Length != pages.Length)
        {
            return false;
        }

        for (var i = 0; i < pages.Length; i++)
        {
            if (!previous[i].Data.AsSpan().SequenceEqual(pages[i].Data))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Visits only as many pages as the current ranking needs.</summary>
    /// <param name="page">Packed names.</param>
    /// <param name="term">Search term.</param>
    /// <param name="live">Changes since the last snapshot.</param>
    /// <param name="matches">Scratch buffer.</param>
    /// <param name="seen">Already ranked results.</param>
    /// <param name="results">Target list.</param>
    private static void Append(DrivePage page, string term, DriveUpdates? live, List<string> matches, HashSet<string> seen, List<SearchResult> results)
    {
        matches.Clear();
        page.Search(term, matches, Limit - results.Count, seen, live);
        foreach (var path in matches)
        {
            results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
        }
    }

    /// <summary>Separates mounted roots from stable persistence identities.</summary>
    /// <param name="roots">Connected roots.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Eligible volume keys.</returns>
    private Dictionary<string, string> Identities(string[] roots, CancellationToken token)
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();
            var serial = Serial(root);
            if (serial != 0)
            {
                paths[root] = Path.Combine(root, serial.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return paths;
    }

    /// <summary>Fills unused positions from the personal ranking.</summary>
    /// <param name="local">Ranked matches.</param>
    /// <param name="live">Pending changes.</param>
    private void AddLocal(IReadOnlyList<SearchResult> local, DriveUpdates? live)
    {
        for (var i = 0; i < local.Count && _ranked.Count < Limit; i++)
        {
            var item = local[i];
            if (live?.Contains(item.Target) != true && _seen.Add(item.Target))
            {
                _ranked.Add(item);
            }
        }
    }

    /// <summary>Streams files, retaining at most one page of uncompressed names.</summary>
    /// <param name="root">Drive root.</param>
    /// <param name="budget">Maximum bytes for this volume.</param>
    /// <param name="volumes">Visible volumes.</param>
    /// <param name="changed">Publication callback.</param>
    /// <param name="partial">Budget status.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Published pages.</returns>
    private DrivePage[] Scan(string root, int budget, Dictionary<string, DrivePage[]> volumes, Action changed, ref bool partial, CancellationToken token)
    {
        const int PublishEvery = 16;
        var pages = new List<DrivePage>();
        var cold = !volumes.TryGetValue(root, out var cached) || cached.Length == 0;
        using var source = Files(root, token).GetEnumerator();
        var names = new List<string>(PageSize);
        while (source.MoveNext())
        {
            names.Clear();
            do
            {
                names.Add(source.Current);
            }
            while (names.Count < PageSize && source.MoveNext());

            token.ThrowIfCancellationRequested();
            var page = DrivePage.Create(names);
            if (page.Data.Length > budget)
            {
                partial = true;
                break;
            }

            budget -= page.Data.Length;
            pages.Add(page);
            if (!cold || pages.Count % PublishEvery != 1)
            {
                continue;
            }

            volumes[root] = [.. pages];
            Publish(volumes, "Indexing", changed);
        }

        return [.. pages];
    }

    /// <summary>Atomically publishes complete page references to the ranking worker.</summary>
    /// <param name="volumes">Current images.</param>
    /// <param name="label">Status label.</param>
    /// <param name="changed">UI notification.</param>
    private void Publish(Dictionary<string, DrivePage[]> volumes, string label, Action changed)
    {
        var pages = new List<DrivePage>();
        var count = 0;
        foreach (var volume in volumes.Values)
        {
            pages.AddRange(volume);
            foreach (var page in volume)
            {
                count += page.Count;
            }
        }

        Status = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{label}   ·   {count:N0} files");
        Volatile.Write(ref _pages, [.. pages]);
        changed();
    }

    /// <summary>Volume serial number query.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Retrieves a volume serial without opening any file contents.</summary>
        /// <param name="root">Mounted volume.</param>
        /// <param name="name">Unused label buffer.</param>
        /// <param name="length">No label requested.</param>
        /// <param name="serial">Volume identifier.</param>
        /// <param name="component">Unused.</param>
        /// <param name="flags">Unused.</param>
        /// <param name="system">Unused.</param>
        /// <param name="capacity">Unused.</param>
        /// <returns>Nonzero on success.</returns>
        [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial int GetVolumeInformation(string root, nint name, uint length, out uint serial, nint component, nint flags, nint system, uint capacity);
    }
}
