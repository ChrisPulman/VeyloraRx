// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Threading.Channels;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;
using Position = (long JournalId, long Next);
using Volume = (string Root, string Key, uint Serial, VeyloraRx.Search.DrivePage[] Pages, bool Verified);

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

    /// <summary>Collects live names under the ranking gate without allocating a callback per keystroke.</summary>
    private readonly Func<string, bool> _collectLive;

    /// <summary>Reused result builder.</summary>
    private readonly List<SearchResult> _ranked = [with(capacity: Limit)];

    /// <summary>Deduplicates cached and personal files.</summary>
    private readonly HashSet<string> _seen = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>User-local database directory.</summary>
    private readonly string _directory;

    /// <summary>Rebuild requests, including drive arrival and watch loss.</summary>
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Serializes progress notifications independently of queries and cancellation.</summary>
    private readonly Lock _publicationGate = new();

    /// <summary>Coordinates device notifications with short snapshot swaps only.</summary>
    private readonly Lock _snapshotGate = new();

    /// <summary>Current background pass, owned by the request loop.</summary>
    private CancellationTokenSource? _scan;

    /// <summary>Requires a fresh enumeration before publishing results after lost events.</summary>
    private int _repair;

    /// <summary>Immutable pages read by the ranking worker.</summary>
    private DrivePage[] _pages = [];

    /// <summary>Changes since the current enumeration began.</summary>
    private DriveUpdates? _updates;

    /// <summary>Initializes a new instance of the <see cref="DriveCatalog"/> class.</summary>
    /// <param name="directory">Private cache directory.</param>
    internal DriveCatalog(string directory)
    {
        _directory = directory;
        _collectLive = path =>
        {
            _matches.Add(path);
            return _matches.Count < Limit;
        };
    }

    /// <summary>Gets the root discovery strategy.</summary>
    internal Func<string[]> Roots { get; init; } = DriveScan.Roots;

    /// <summary>Gets the packed page budget, shared between connected drives.</summary>
    internal int Budget { get; init; } = DefaultBudget;

    /// <summary>Gets the background file provider.</summary>
    internal Func<string, CancellationToken, IEnumerable<string>>? Files { get; init; }

    /// <summary>Gets the optional indexing service transport for a local drive.</summary>
    internal Func<char, int, CancellationToken, Task<NtfsImage?>> Fetch { get; init; } = NtfsClient.FetchAsync;

    /// <summary>Gets the optional local volume journal reader.</summary>
    internal Func<string, CancellationToken, Position?> Journal { get; init; } = ReadJournal;

    /// <summary>Gets the bounded reader for provisional reuse across data-only changes.</summary>
    internal Func<string, Position, Position, CancellationToken, bool> ContentOnly { get; init; } = ReadContentChanges;

    /// <summary>Gets the stable volume identity provider.</summary>
    internal Func<string, uint> Serial { get; init; } = ReadSerial;

    /// <summary>Gets or sets whether new scans may open the shared database.</summary>
    internal bool Persistent { get; set; } = true;

    /// <summary>Gets current indexing progress.</summary>
    internal string Status
    {
        get
        {
            lock (_snapshotGate)
            {
                return DescribeStatus(field, _updates?.PendingWrites ?? 0);
            }
        }

        private set;
    } = "Reading connected drives…";

    /// <summary>Combines scan progress with write watcher health without changing the saved scan outcome.</summary>
    /// <param name="status">Last published scan label.</param>
    /// <param name="pending">Number of unavailable write watches.</param>
    /// <returns>Current status for search and settings.</returns>
    internal static string DescribeStatus(string status, int pending)
    {
        const string Complete = "Drive index";
        if (pending == 0)
        {
            return status;
        }

        var label = status.StartsWith(Complete, StringComparison.Ordinal)
            ? string.Concat("Partial index", status.AsSpan(Complete.Length))
            : status;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{label}   ·   Retrying write watches: {pending}");
    }

    /// <summary>Accepts only local drive-letter roots for service requests.</summary>
    /// <param name="root">Discovered mount point.</param>
    /// <returns>Uppercase drive letter or null for non-drive roots.</returns>
    internal static char? ServiceDrive(string root) =>
        root.Length != 0 && char.IsAsciiLetter(root[0]) && root.AsSpan(1).SequenceEqual(":\\") ? char.ToUpperInvariant(root[0]) : null;

    /// <summary>Queries the journal on an ordinary drive root without requesting raw volume access.</summary>
    /// <param name="root">Discovered mount point.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>The current journal identity and offset, or null for other locations.</returns>
    internal static Position? ReadJournal(string root, CancellationToken token) =>
        Path.GetPathRoot(root) == root ? QueryJournal(root, new DriveInfo(root).DriveType, token) : null;

    /// <summary>Skips remote providers and uses a metadata-only handle for local volumes.</summary>
    /// <param name="root">Drive root.</param>
    /// <param name="type">Discovered drive type.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>Journal position for local storage.</returns>
    internal static Position? QueryJournal(string root, DriveType type, CancellationToken token)
    {
        if (type == DriveType.Network)
        {
            return null;
        }

        using var volume = new NtfsVolume(root[0], false);
        return new NtfsFeed(volume.Read).Checkpoint(token);
    }

    /// <summary>Uses an ordinary local root handle to examine an advanced journal without reading names.</summary>
    /// <param name="root">Local drive root previously sampled by the journal provider.</param>
    /// <param name="saved">Persisted generation.</param>
    /// <param name="current">Current watermark on the same journal.</param>
    /// <param name="token">Inventory lifetime.</param>
    /// <returns>Whether the cache can be shown while reconciling.</returns>
    internal static bool ReadContentChanges(string root, Position saved, Position current, CancellationToken token)
    {
        if (Path.GetPathRoot(root) != root)
        {
            return false;
        }

        using var volume = new NtfsVolume(root[0], false);
        return new NtfsFeed(volume.Read).HasOnlyDataChanges(saved, current.Next, token);
    }

    /// <summary>Classifies optional provider failures.</summary>
    /// <param name="error">Provider failure.</param>
    /// <returns>Whether the remaining drives can proceed.</returns>
    internal static bool Recoverable(Exception error) => error is IOException or InvalidDataException or ArgumentException
        or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException;

    /// <summary>Returns a stable volume serial, or zero when persistence would be ambiguous.</summary>
    /// <param name="root">Root path.</param>
    /// <returns>Serial supplied by the filesystem.</returns>
    internal static uint ReadSerial(string root) =>
        NativeMethods.GetVolumeInformation(root, 0, 0, out var serial, 0, 0, 0, 0) != 0 ? serial : 0;

    /// <summary>Withdraws stale paths immediately without waiting for volume I/O on the window thread.</summary>
    internal void Invalidate()
    {
        lock (_snapshotGate)
        {
            _ = _scan?.CancelAsync();
            _pages = [];
            _updates = null;
            Status = "Reading connected drives…";
            Repair();
        }
    }

    /// <summary>Requests one additional rebuild.</summary>
    internal void Request() => _ = _requests.Writer.TryWrite(true);

    /// <summary>Queues one scan without republishing a snapshot known to have missed changes.</summary>
    internal void Repair()
    {
        _ = Interlocked.Exchange(ref _repair, 1);
        Request();
    }

    /// <summary>Stops the request loop.</summary>
    internal void Stop() => _ = _requests.Writer.TryComplete();

    /// <summary>Loads cached images before reconciling the live volumes.</summary>
    /// <param name="changed">Lightweight publisher notification.</param>
    /// <param name="token">Desktop lifetime.</param>
    /// <returns>Background operation.</returns>
    internal async Task RunAsync(Action changed, CancellationToken token)
    {
        DriveUpdates? watches = null;
        var repair = false;
        try
        {
            while (await _requests.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                using var scan = CancellationTokenSource.CreateLinkedTokenSource(token);
                lock (_snapshotGate)
                {
                    _ = _requests.Reader.TryRead(out _);
                    _scan = scan;
                    repair |= Interlocked.Exchange(ref _repair, 0) != 0;
                }

                try
                {
                    var roots = Roots();
                    watches?.Dispose();
                    watches = new(roots, _directory, changed, Repair);
                    await watches.Ready.WaitAsync(scan.Token).ConfigureAwait(false);
                    lock (_snapshotGate)
                    {
                        scan.Token.ThrowIfCancellationRequested();
                        _pages = [];
                        _updates = watches;
                    }

                    await RefreshAsync(roots, watches.Partial, changed, scan.Token, repair).ConfigureAwait(false);
                    repair = false;
                }
                catch (OperationCanceledException) when (scan.IsCancellationRequested)
                {
                    token.ThrowIfCancellationRequested();
                }
                finally
                {
                    lock (_snapshotGate)
                    {
                        _scan = null;
                    }
                }
            }
        }
        finally
        {
            lock (_snapshotGate)
            {
                _updates = null;
            }

            watches?.Dispose();
        }
    }

    /// <summary>Combines filename results in memory or evaluates explicit file predicates on the caller's worker.</summary>
    /// <param name="term">Filename fragment.</param>
    /// <param name="local">Ranked personal files.</param>
    /// <param name="obsolete">Whether a newer query is pending.</param>
    /// <param name="token">Ranking lifetime.</param>
    /// <returns>Bounded results.</returns>
    internal IReadOnlyList<SearchResult> Search(string term, IReadOnlyList<SearchResult> local, Func<bool> obsolete, CancellationToken token)
    {
        if (FileQuery.Parse(term) is { } query)
        {
            return Filter(query, obsolete, token);
        }

        lock (_rankingGate)
        {
            if (term.Length == 0)
            {
                return local;
            }

            DriveUpdates? live;
            DrivePage[] pages;
            lock (_snapshotGate)
            {
                live = _updates;
                pages = _pages;
            }

            var matches = _matches;
            var results = _ranked;
            var seen = _seen;
            matches.Clear();
            results.Clear();
            seen.Clear();
            if (live is not null && !live.Visit(term, _collectLive, obsolete, token))
            {
                matches.Clear();
                return [];
            }

            foreach (var path in matches)
            {
                _ = seen.Add(path);
                results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
            }

            AddLocal(local, live);
            foreach (var page in pages)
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
    /// <param name="repair">Use restored pages only for persistence comparisons after event loss.</param>
    /// <returns>Completion.</returns>
    internal async Task RefreshAsync(string[] roots, bool partial, Action changed, CancellationToken token, bool repair = false)
    {
        var budget = Budget / Math.Max(1, roots.Length);
        var volumes = Identities(roots, token, out var identified);
        DriveCache? cache = null;

        try
        {
            if (Persistent && identified)
            {
                try
                {
                    cache = await OpenCacheAsync(_directory, token).ConfigureAwait(false);
                    if (!repair)
                    {
                        partial |= RestoreVolumes(cache, volumes, budget, token);
                    }
                }
                catch (Exception error) when (Recoverable(error))
                {
                    partial = true;
                }
            }

            Publish(volumes, "Refreshing", changed, token);
            partial |= await ScanVolumesAsync(volumes, cache, budget, changed, repair, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _ = await CloseAsync(cache).ConfigureAwait(false);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        }

        partial |= !await CloseAsync(cache).ConfigureAwait(false);
        Publish(volumes, partial ? "Partial index" : "Drive index", changed, token);
    }

    /// <summary>Uses one replacement database if the original checkpoint or journal cannot be decoded.</summary>
    /// <param name="directory">Private search state folder.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>The active shared cache.</returns>
    private static async ValueTask<DriveCache> OpenCacheAsync(string directory, CancellationToken token)
    {
        var recovery = Path.Combine(directory, "Files.recovered.dbrx");
        if (!File.Exists(recovery))
        {
            try
            {
                return await DriveCache.OpenAsync(Path.Combine(directory, "Files.dbrx"), token).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                // Preserve the original checkpoint and its journal. Never roll over for access or sharing failures.
            }
        }

        return await DriveCache.OpenAsync(recovery, token).ConfigureAwait(false);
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
    /// <param name="buffers">Immutable buffers from one database snapshot.</param>
    /// <param name="root">Drive root.</param>
    /// <param name="budget">Maximum retained bytes.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Validated page set.</returns>
    private static DrivePage[] Restore(IReadOnlyList<byte[]> buffers, string root, int budget, CancellationToken token)
    {
        var pages = new List<DrivePage>();
        foreach (var data in buffers)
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
    /// <param name="cursor">Verified journal position for an uninterrupted scan.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Commit and checkpoint completion.</returns>
    private static async Task<bool> PersistAsync(DriveCache cache, string root, DrivePage[] pages, Position? cursor, CancellationToken token)
    {
        try
        {
            await cache.ReplacePagesAsync(root, pages, cursor, token).ConfigureAwait(false);

            return true;
        }
        catch (Exception error) when (Recoverable(error))
        {
            return false;
        }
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

    /// <summary>Joins a packed path in temporary storage for live overlay and predicate checks.</summary>
    /// <param name="directory">Directory including its separator.</param>
    /// <param name="name">File name.</param>
    /// <param name="live">Changes since the last snapshot.</param>
    /// <param name="accept">Checks candidates and collects matches.</param>
    /// <returns>Whether to keep scanning.</returns>
    private static bool VisitCandidate(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, DriveUpdates? live, Func<ReadOnlySpan<char>, string?, bool> accept)
    {
        const int StackLimit = 512;
        var length = directory.Length + name.Length;
        char[]? rented = null;
        Span<char> path = length <= StackLimit ? stackalloc char[length] : (rented = System.Buffers.ArrayPool<char>.Shared.Rent(length)).AsSpan(0, length);
        try
        {
            directory.CopyTo(path);
            name.CopyTo(path[directory.Length..]);
            return live?.Contains(path) == true || accept(path, null);
        }
        finally
        {
            if (rented is not null)
            {
                System.Buffers.ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Evaluates live changes and indexed candidates without holding shared locks during file I/O.</summary>
    /// <param name="query">Parsed predicates.</param>
    /// <param name="obsolete">Whether a newer launcher request is pending.</param>
    /// <param name="token">Search lifetime.</param>
    /// <returns>Matching files in publication order, with live changes first.</returns>
    private List<SearchResult> Filter(FileQuery query, Func<bool> obsolete, CancellationToken token)
    {
        DriveUpdates? live;
        DrivePage[] pages;
        lock (_snapshotGate)
        {
            live = _updates;
            pages = _pages;
        }

        var results = new List<SearchResult>(Limit);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (live is not null)
        {
            live.TrackWrites();
            if (!live.Visit(query.Name, path => Accept(path, path), obsolete, token))
            {
                results.Clear();
                return results;
            }
        }

        Func<ReadOnlySpan<char>, string?, bool> accept = Accept;
        Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit = (directory, name) => VisitCandidate(directory, name, live, accept);
        foreach (var page in pages)
        {
            token.ThrowIfCancellationRequested();
            if (results.Count == Limit || obsolete())
            {
                break;
            }

            page.Visit(query.Name, visit);
        }

        return results;

        bool Accept(ReadOnlySpan<char> candidate, string? existing)
        {
            token.ThrowIfCancellationRequested();
            if (obsolete())
            {
                return false;
            }

            if (!query.MatchesPath(candidate) || seen.GetAlternateLookup<ReadOnlySpan<char>>().Contains(candidate))
            {
                return true;
            }

            var path = existing ?? new string(candidate);
            if (query.MatchesData(path, null, obsolete, token))
            {
                _ = seen.Add(path);
                results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
            }

            return results.Count < Limit;
        }
    }

    /// <summary>Assigns one stable slot per mounted root in discovery order.</summary>
    /// <param name="roots">Connected roots.</param>
    /// <param name="token">Cancellation.</param>
    /// <param name="identified">Whether any root can be persisted.</param>
    /// <returns>Ordered volume identities and empty page sets.</returns>
    private Volume[] Identities(string[] roots, CancellationToken token, out bool identified)
    {
        var volumes = new Volume[roots.Length];
        identified = false;
        for (var index = 0; index < roots.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var root = roots[index];
            var serial = Serial(root);
            var key = string.Empty;
            if (serial != 0)
            {
                identified = true;
                key = Path.Combine(root, serial.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
            }

            volumes[index] = (root, key, serial, [], false);
        }

        return volumes;
    }

    /// <summary>Rejects restored data if the drive changed while the database was loading.</summary>
    /// <param name="cache">Shared database.</param>
    /// <param name="volumes">Ordered volume slots.</param>
    /// <param name="budget">Per-volume memory limit.</param>
    /// <param name="token">Pass lifetime.</param>
    /// <returns>Whether any image was rejected.</returns>
    private bool RestoreVolumes(DriveCache cache, Volume[] volumes, int budget, CancellationToken token)
    {
        var partial = false;
        foreach (ref var volume in volumes.AsSpan())
        {
            if (volume.Serial == 0)
            {
                continue;
            }

            try
            {
                var (buffers, cursor) = cache.ReadGeneration(volume.Key);
                var exact = false;
                if (cursor is { } saved)
                {
                    var current = Sample(volume.Root, token);
                    exact = Nullable.Equals(cursor, current);
                    if (!exact && !CanPreview(volume.Root, saved, current, token))
                    {
                        continue;
                    }
                }

                var restored = Restore(buffers, volume.Root, budget, token);
                if (Serial(volume.Root) == volume.Serial)
                {
                    volume.Pages = restored;
                    volume.Verified = exact && restored.Length == buffers.Count;
                    continue;
                }
            }
            catch (Exception error) when (Recoverable(error))
            {
                // A fresh scan can replace a damaged volume independently.
            }

            partial = true;
        }

        return partial;
    }

    /// <summary>Permits early results only for an advancing, readable journal on the same volume.</summary>
    /// <param name="root">Drive being restored.</param>
    /// <param name="saved">Persisted generation.</param>
    /// <param name="current">Optional new watermark.</param>
    /// <param name="token">Inventory lifetime.</param>
    /// <returns>Whether to show the cached pages during the required fresh scan.</returns>
    private bool CanPreview(string root, Position saved, Position? current, CancellationToken token)
    {
        try
        {
            return current is { } end && end.JournalId == saved.JournalId && end.Next > saved.Next && ContentOnly(root, saved, end, token);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception || Recoverable(error))
        {
            return false;
        }
    }

    /// <summary>Stages an entire service response before allowing publication or persistence.</summary>
    /// <param name="volume">Current volume identity.</param>
    /// <param name="budget">Packed bytes available.</param>
    /// <param name="cursor">Local preflight checkpoint.</param>
    /// <param name="token">Pass lifetime.</param>
    /// <returns>Verified, complete pages or null to enumerate locally.</returns>
    private async Task<(DrivePage[] Pages, Position Cursor)?> TryFetchAsync(Volume volume, int budget, Position? cursor, CancellationToken token)
    {
        if (cursor is not { } start || ServiceDrive(volume.Root) is not { } drive)
        {
            return null;
        }

        try
        {
            var image = await Fetch(drive, budget, token).ConfigureAwait(false);
            if (image is null || image.Serial != volume.Serial || image.Cursor.JournalId != start.JournalId || image.Cursor.Next < start.Next)
            {
                return null;
            }

            var pages = Restore(image.Pages, volume.Root, budget, token);
            return pages.Length == image.Pages.Length && Nullable.Equals(image.Cursor, Sample(volume.Root, token)) ? (pages, image.Cursor) : null;
        }
        catch (OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
        catch (Exception error) when (Recoverable(error) || error is TimeoutException)
        {
            return null;
        }
    }

    /// <summary>Allows a second root to progress while a filesystem call stalls on the first.</summary>
    /// <param name="volumes">Fixed slots shared by the workers.</param>
    /// <param name="cache">Optional shared database.</param>
    /// <param name="budget">Packed byte limit per drive.</param>
    /// <param name="changed">Serialized change callback.</param>
    /// <param name="repair">Forces a local enumeration after lost events.</param>
    /// <param name="token">Pass lifetime.</param>
    /// <returns>Whether any volume was incomplete.</returns>
    private async Task<bool> ScanVolumesAsync(Volume[] volumes, DriveCache? cache, int budget, Action changed, bool repair, CancellationToken token)
    {
        const int Workers = 2;
        using var writer = new SemaphoreSlim(1, 1);
        var incomplete = 0;
        if (volumes.Length == 1)
        {
            await ProcessAsync(0, token).ConfigureAwait(false);
        }
        else
        {
            var options = new ParallelOptions { MaxDegreeOfParallelism = Workers, CancellationToken = token };
            await Parallel.ForAsync(0, volumes.Length, options, ProcessAsync).ConfigureAwait(false);
        }

        return incomplete != 0;

        async ValueTask ProcessAsync(int index, CancellationToken lifetime)
        {
            var volume = volumes[index];
            var partial = false;
            try
            {
                // The parallel worker token can lag behind cancellation of the current index generation.
                if (volume.Verified)
                {
                    ValidateVolume(volume.Root, volume.Serial, token);
                    return;
                }

                var cursor = cache is null || volume.Serial == 0 ? null : Sample(volume.Root, token);
                var image = repair ? null : await TryFetchAsync(volume, budget, cursor, token).ConfigureAwait(false);
                var (pages, incompleteScan) = Scan(image, index, budget, volumes, changed, ref cursor, token);
                partial = incompleteScan;
                ValidateVolume(volume.Root, volume.Serial, lifetime);
                Update(volumes, index, pages, changed, token);
                if (cache is not null && volume.Serial != 0)
                {
                    await writer.WaitAsync(lifetime).ConfigureAwait(false);
                    try
                    {
                        ValidateVolume(volume.Root, volume.Serial, token);
                        partial |= !await PersistAsync(cache, volume.Key, pages, cursor, token).ConfigureAwait(false);
                    }
                    finally
                    {
                        _ = writer.Release();
                    }
                }
            }
            catch (Exception error) when (Recoverable(error))
            {
                partial = true;
                Update(volumes, index, [], changed, token);
            }

            if (partial)
            {
                _ = Interlocked.Exchange(ref incomplete, 1);
            }
        }
    }

    /// <summary>Publishes one complete or progressive result without reordering other volumes.</summary>
    /// <param name="volumes">All slots in discovery order.</param>
    /// <param name="index">Updated slot.</param>
    /// <param name="pages">Current immutable pages.</param>
    /// <param name="changed">Publication callback.</param>
    /// <param name="token">Pass lifetime.</param>
    private void Update(Volume[] volumes, int index, DrivePage[] pages, Action changed, CancellationToken token)
    {
        lock (_publicationGate)
        {
            volumes[index].Pages = pages;
            Publish(volumes, "Indexing", changed, token);
        }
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

    /// <summary>Rejects a detached or reassigned volume before exposing its pages.</summary>
    /// <param name="root">Mounted path.</param>
    /// <param name="serial">Initial identity, or zero for memory-only indexing.</param>
    /// <param name="token">Current pass.</param>
    /// <exception cref="IOException">The mounted volume changed.</exception>
    private void ValidateVolume(string root, uint serial, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (serial != 0 && Serial(root) != serial)
        {
            throw new IOException("Volume changed during indexing.");
        }
    }

    /// <summary>Turns missing journal access into normal directory traversal.</summary>
    /// <param name="root">Volume root.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>Optional position.</returns>
    private Position? Sample(string root, CancellationToken token)
    {
        try
        {
            return Journal(root, token);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception || Recoverable(error))
        {
            return null;
        }
    }

    /// <summary>Uses a verified image or streams local files one page at a time.</summary>
    /// <param name="image">Complete service response and its matching journal checkpoint.</param>
    /// <param name="index">Volume slot.</param>
    /// <param name="budget">Maximum bytes for this volume.</param>
    /// <param name="volumes">Visible volumes.</param>
    /// <param name="changed">Publication callback.</param>
    /// <param name="cursor">Retained only for a complete scan with no intervening writes.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Published pages and whether any paths were missed.</returns>
    private (DrivePage[] Pages, bool Partial) Scan((DrivePage[] Pages, Position Cursor)? image, int index, int budget, Volume[] volumes, Action changed, ref Position? cursor, CancellationToken token)
    {
        if (image is { } accepted)
        {
            cursor = accepted.Cursor;
            return (accepted.Pages, false);
        }

        var root = volumes[index].Root;
        var partial = false;
        using var source = (Files?.Invoke(root, token) ?? DriveScan.Files(root, () => partial = true, token)).GetEnumerator();
        var pages = Pack(source, index, budget, volumes, changed, ref partial, token);
        if (partial || (cursor.HasValue && !Nullable.Equals(cursor, Sample(root, token))))
        {
            cursor = null;
        }

        return (pages, partial);
    }

    /// <summary>Streams files, retaining at most one page of uncompressed names.</summary>
    /// <param name="source">Active file inventory.</param>
    /// <param name="index">Volume slot.</param>
    /// <param name="budget">Maximum bytes for this volume.</param>
    /// <param name="volumes">Visible volumes.</param>
    /// <param name="changed">Publication callback.</param>
    /// <param name="partial">Budget status.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Published pages.</returns>
    private DrivePage[] Pack(IEnumerator<string> source, int index, int budget, Volume[] volumes, Action changed, ref bool partial, CancellationToken token)
    {
        const int PublishEvery = 16;
        var (root, _, serial, cached, _) = volumes[index];
        var pages = new List<DrivePage>(cached.Length);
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
            var page = pages.Count < cached.Length ? cached[pages.Count].Refresh(names) : DrivePage.Create(names);
            if (page.Data.Length > budget)
            {
                partial = true;
                break;
            }

            budget -= page.Data.Length;
            pages.Add(page);
            if (cached.Length != 0 || pages.Count % PublishEvery != 1)
            {
                continue;
            }

            ValidateVolume(root, serial, token);
            Update(volumes, index, [.. pages], changed, token);
        }

        return [.. pages];
    }

    /// <summary>Atomically publishes complete page references to the ranking worker.</summary>
    /// <param name="volumes">Current images.</param>
    /// <param name="label">Status label.</param>
    /// <param name="changed">UI notification.</param>
    /// <param name="token">Current scan lifetime.</param>
    private void Publish(Volume[] volumes, string label, Action changed, CancellationToken token)
    {
        var length = 0;
        foreach (var (_, _, _, volume, _) in volumes)
        {
            length += volume.Length;
        }

        var image = new DrivePage[length];
        var offset = 0;
        var count = 0;
        foreach (var (_, _, _, volume, _) in volumes)
        {
            volume.CopyTo(image, offset);
            offset += volume.Length;
            foreach (var page in volume)
            {
                count += page.Count;
            }
        }

        var status = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{label}   ·   {count:N0} files");
        lock (_snapshotGate)
        {
            token.ThrowIfCancellationRequested();
            Status = status;
            _pages = image;
        }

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
