// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security;
using System.Threading.Channels;
using Change = (long Version, int NameOffset);

namespace VeyloraRx.Search;

/// <summary>Retains a bounded overlay of changed file names between persistent drive scans.</summary>
[DebuggerDisplay("Partial = {Partial}")]
public sealed class DriveUpdates : IDisposable
{
    /// <summary>Bounds the total number of changed paths.</summary>
    private const int MaximumEntries = 8192;

    /// <summary>Bounds the retained UTF-16 path data to eight megabytes.</summary>
    private const int MaximumCharacters = 4_194_304;

    /// <summary>Coalesces filename bursts before checking metadata.</summary>
    private const int DelayMilliseconds = 75;

    /// <summary>Limits metadata work in a single coalesced batch.</summary>
    private const int BatchSize = 128;

    /// <summary>Maximum dictionary entries inspected while a search holds the watcher lock.</summary>
    private const int SearchBatch = 64;

    /// <summary>Bounds ancestor checks even for unusually deep paths.</summary>
    private const int MaximumDepth = 256;

    /// <summary>Protects the bounded overlay and watcher lifetime.</summary>
    private readonly Lock _gate = new();

    /// <summary>Shares the ordinal span lookup across queries and ancestor checks for this overlay.</summary>
    private readonly Dictionary<string, Change>.AlternateLookup<ReadOnlySpan<char>> _paths;

    /// <summary>Stores the filename offset for verified paths and a negative offset for suppressed paths.</summary>
    private readonly Dictionary<string, Change> _entries = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Coalesces repeated paths before metadata checks.</summary>
    private readonly HashSet<string> _pending = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Owns successfully initialized native watches.</summary>
    private readonly List<IDisposable> _watchers = [];

    /// <summary>Signals the single worker without queuing an item per event.</summary>
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(1);

    /// <summary>Cancels entered subtree traversals when this overlay is retired.</summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Retains the shutdown token independently of its disposed source.</summary>
    private readonly CancellationToken _token;

    /// <summary>Exposes background initialization completion to independent boundary tests.</summary>
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Tracks worker shutdown without blocking disposal.</summary>
    private readonly Task _completion;

    /// <summary>Retains a defensive copy of requested roots.</summary>
    private readonly string[] _roots;

    /// <summary>One reusable callback for all subtrees on this worker.</summary>
    private readonly Func<string, bool> _obsolete;

    /// <summary>Records normalized watcher roots for bounded ancestor checks.</summary>
    private readonly HashSet<string> _watchedRoots = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Identifies the excluded cache subtree.</summary>
    private readonly string _cache;

    /// <summary>Cached boundary for descendant checks on every watcher notification.</summary>
    private readonly string _cachePrefix;

    /// <summary>Notifies a completed batch or a failed watcher startup.</summary>
    private readonly Action _changed;

    /// <summary>Requests replacement after lost events.</summary>
    private readonly Action _overflow;

    /// <summary>Creates operating-system watchers on the worker.</summary>
    private readonly Func<string, Action<string>, Action<string, string>, Action, IDisposable> _watch;

    /// <summary>Reads metadata on the worker.</summary>
    private readonly Func<string, FileAttributes> _attributes;

    /// <summary>Limits the retained entries.</summary>
    private readonly int _maxEntries;

    /// <summary>Limits the retained path characters.</summary>
    private readonly int _maxCharacters;

    /// <summary>Tracks retained path characters.</summary>
    private int _characters;

    /// <summary>Schedules write watches only after an explicit predicate search.</summary>
    private int _trackWrites;

    /// <summary>Coalesces metadata changes until a query requests another update.</summary>
    private int _armed;

    /// <summary>Last directory confirmed on this worker after an unrelated change.</summary>
    private string? _confirmedDirectory;

    /// <summary>Event sequence when the cached directory was checked.</summary>
    private long _confirmedVersion;

    /// <summary>Event version being enumerated by the single metadata worker.</summary>
    private long _scanVersion;

    /// <summary>Distinguishes metadata work superseded by a later event.</summary>
    private long _version;

    /// <summary>Invalidates suspended enumerators on insertion, suppression and visibility publication.</summary>
    private long _revision;

    /// <summary>Stops late events and worker notifications.</summary>
    private bool _disposed;

    /// <summary>Marks lost events requiring replacement.</summary>
    private volatile bool _failed;

    /// <summary>Tracks the one repair notification independently of blocked metadata reads.</summary>
    private Task _notification = Task.CompletedTask;

    /// <summary>Completes when all unavailable write watches start or the generation retires.</summary>
    private Task _writeRecovery = Task.CompletedTask;

    /// <summary>Number of roots still waiting for a write watch.</summary>
    private volatile int _pendingWrites;

    /// <summary>Tracks unavailable roots or lost watcher events.</summary>
    private bool _partial;

    /// <summary>Initializes a new instance of the <see cref="DriveUpdates"/> class.</summary>
    /// <param name="roots">Connected directories to watch.</param>
    /// <param name="cacheDirectory">Directory excluded together with all cache files and sidecars.</param>
    /// <param name="changed">Receives coalesced notifications on the background worker.</param>
    /// <param name="overflow">Receives one request to rebuild and replace this overlay after lost events.</param>
    public DriveUpdates(string[] roots, string cacheDirectory, Action changed, Action overflow)
        : this(roots, cacheDirectory, changed, overflow, CreateWatcher, File.GetAttributes, (MaximumEntries, MaximumCharacters))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DriveUpdates"/> class.</summary>
    /// <param name="roots">Directories to watch.</param>
    /// <param name="cacheDirectory">Excluded cache directory.</param>
    /// <param name="changed">Coalesced notification.</param>
    /// <param name="overflow">Lost-event notification.</param>
    /// <param name="watch">Watcher factory, invoked only on the worker.</param>
    /// <param name="attributes">Metadata provider, invoked only on the worker.</param>
    /// <param name="limits">Maximum retained changed paths and path characters.</param>
    internal DriveUpdates(
        string[] roots,
        string cacheDirectory,
        Action changed,
        Action overflow,
        Func<string, Action<string>, Action<string, string>, Action, IDisposable> watch,
        Func<string, FileAttributes> attributes,
        (int Entries, int Characters) limits)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(overflow);
        _roots = (string[])roots.Clone();
        _cache = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cacheDirectory));
        _cachePrefix = _cache + Path.DirectorySeparatorChar;
        _changed = changed;
        _overflow = overflow;
        _watch = watch;
        _attributes = attributes;
        _paths = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        _maxEntries = limits.Entries;
        _maxCharacters = limits.Characters;
        _obsolete = DirectoryObsolete;
        _token = _stop.Token;
        _completion = Task.Run(RunAsync);
    }

    /// <summary>Gets whether any requested watch was unavailable or lost events.</summary>
    public bool Partial
    {
        get
        {
            lock (_gate)
            {
                return _partial || _pendingWrites != 0;
            }
        }
    }

    /// <summary>Gets the number of roots currently waiting for write notifications.</summary>
    public int PendingWrites => _pendingWrites;

    /// <summary>Gets completion of background watcher initialization before a drive scan begins.</summary>
    public Task Ready => _ready.Task;

    /// <summary>Gets worker completion after disposal without blocking on metadata during disposal.</summary>
    public Task Completion => _completion;

    /// <summary>Gets whether ranking should skip the entire untrusted page inventory.</summary>
    internal bool LostEvents => _failed;

    /// <summary>Gets whether this generation no longer accepts changes under the gate.</summary>
    private bool Retired => _disposed || _failed;

    /// <summary>Requests an update on the next write without adding timestamp changes to the path overlay.</summary>
    public void TrackWrites()
    {
        _ = Interlocked.Exchange(ref _armed, 1);
        if (Interlocked.CompareExchange(ref _trackWrites, 1, 0) == 0)
        {
            _ = _wake.Writer.TryWrite(true);
        }
    }

    /// <summary>Appends matching visible changed files without performing filesystem operations.</summary>
    /// <param name="query">Case-insensitive filename substring.</param>
    /// <param name="matches">The caller-owned result list.</param>
    /// <param name="limit">Maximum total result count.</param>
    public void Find(string query, List<string> matches, int limit)
    {
        lock (_gate)
        {
            if (_failed)
            {
                return;
            }

            foreach (var entry in _entries)
            {
                if (matches.Count >= limit)
                {
                    break;
                }

                if (Matches(entry, query))
                {
                    matches.Add(entry.Key);
                }
            }
        }
    }

    /// <summary>Visits changed names in bounded batches, releasing the watcher lock before user work.</summary>
    /// <param name="query">Required filename fragment.</param>
    /// <param name="accept">Processes one visible path and returns whether to continue.</param>
    /// <param name="obsolete">Reports whether a newer query is waiting.</param>
    /// <param name="token">Search lifetime.</param>
    /// <returns>False if the caller must discard its results because the view changed or the query expired.</returns>
    public bool Visit(string query, Func<string, bool> accept, Func<bool> obsolete, CancellationToken token)
    {
        long revision;
        Dictionary<string, Change>.Enumerator cursor;
        lock (_gate)
        {
            revision = _revision;
            cursor = _entries.GetEnumerator();
        }

        PathBatch paths = default;
        var more = true;
        while (more)
        {
            token.ThrowIfCancellationRequested();
            if (obsolete())
            {
                return false;
            }

            var count = 0;
            lock (_gate)
            {
                if (Retired || revision != _revision)
                {
                    return false;
                }

                more = ReadBatch(query, ref cursor, ref paths, out count);
            }

            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                if (accept(paths[i]) && Volatile.Read(ref _revision) == revision)
                {
                    continue;
                }

                more = false;
                break;
            }
        }

        lock (_gate)
        {
            return !Retired && revision == _revision;
        }
    }

    /// <summary>Checks whether a cached path was changed, deleted, renamed, or awaits metadata verification.</summary>
    /// <param name="path">A fully qualified cached path.</param>
    /// <returns>Whether the cached copy should be suppressed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(string path) => Contains(path.AsSpan());

    /// <summary>Checks a packed candidate without materialising its full path.</summary>
    /// <param name="path">Full path to test.</param>
    /// <returns>Whether live changes supersede this indexed entry.</returns>
    public bool Contains(ReadOnlySpan<char> path)
    {
        lock (_gate)
        {
            return _failed || _paths.ContainsKey(path) || Superseded(path, -1);
        }
    }

    /// <summary>Stops accepting events and closes native watches without waiting on filesystem metadata.</summary>
    public void Dispose()
    {
        IDisposable[] watchers;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Volatile.Write(ref _revision, _revision + 1);
            _stop.Cancel();
            _stop.Dispose();
            watchers = [.. _watchers];
            _watchers.Clear();
            _ = _wake.Writer.TryComplete();
        }

        foreach (var watcher in watchers)
        {
            watcher.Dispose();
        }
    }

    /// <summary>Signals one refresh outside the cache directory.</summary>
    /// <param name="sender">Event source.</param>
    /// <param name="args">Changed path.</param>
    internal void OnWrite(object sender, FileSystemEventArgs args)
    {
        if (!IsCache(args.FullPath) && Interlocked.Exchange(ref _armed, 0) != 0)
        {
            _ = _wake.Writer.TryWrite(true);
        }
    }

    /// <summary>Requests a fresh generation if write notifications are lost.</summary>
    /// <param name="sender">Event source.</param>
    /// <param name="args">Native error.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnWriteError(object sender, ErrorEventArgs args) => Fail();

    /// <summary>Creates the filename-only native watcher; directory churn does not request rescans.</summary>
    /// <param name="root">Directory to watch.</param>
    /// <param name="changed">Filename change receiver.</param>
    /// <param name="renamed">Old and new filename receiver.</param>
    /// <param name="failed">Lost-event receiver.</param>
    /// <returns>The owned native watch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IDisposable CreateWatcher(string root, Action<string> changed, Action<string, string> renamed, Action failed) =>
        new DriveUpdatesWatch(new FileSystemWatcher(root), changed, renamed, failed);

    /// <summary>Recognizes ordinary unavailable filesystem and watcher operations.</summary>
    /// <param name="error">Operating-system failure.</param>
    /// <returns>Whether the failed operation should be skipped.</returns>
    private static bool Unavailable(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;

    /// <summary>Runs initialization, bounded metadata batches, and coalesced callbacks on one worker.</summary>
    /// <returns>Completion after shutdown.</returns>
    private async Task RunAsync()
    {
        try
        {
            StartWatches();
        }
        catch (Exception error)
        {
            _ready.SetException(error);
            Dispose();
            throw;
        }

        List<KeyValuePair<string, Change>> batch = [];
        _ready.SetResult();
        while (await _wake.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            _ = _wake.Reader.TryRead(out _);
            await Task.Delay(DelayMilliseconds).ConfigureAwait(false);
            lock (_gate)
            {
                if (Retired)
                {
                    break;
                }

                TakeBatch(batch);
                foreach (var entry in batch)
                {
                    _ = _pending.Remove(entry.Key);
                }
            }

            StartWriteWatches();

            foreach (var entry in batch)
            {
                if (_token.IsCancellationRequested)
                {
                    break;
                }

                Verify(entry);
            }

            batch.Clear();

            lock (_gate)
            {
                if (Retired)
                {
                    break;
                }

                if (_pending.Count > 0)
                {
                    _ = _wake.Writer.TryWrite(true);
                }
            }

            _changed();
        }

        await _writeRecovery.ConfigureAwait(false);
        await _notification.ConfigureAwait(false);
    }

    /// <summary>Isolates unavailable volumes while starting each independent watcher.</summary>
    private void StartWatches()
    {
        foreach (var root in _roots)
        {
            try
            {
                var path = Path.GetFullPath(root);
                if (!_watchedRoots.Add(Path.TrimEndingDirectorySeparator(path)))
                {
                    continue;
                }

                Register(_watch(path, Enqueue, Rename, Fail));
            }
            catch (Exception error) when (Unavailable(error))
            {
                lock (_gate)
                {
                    _partial = true;
                    _ = _wake.Writer.TryWrite(true);
                }
            }
        }
    }

    /// <summary>Observes writes separately so directory timestamp churn cannot retire an entire subtree.</summary>
    private void StartWriteWatches()
    {
        const int Started = 2;
        if (Interlocked.CompareExchange(ref _trackWrites, Started, 1) != 1)
        {
            return;
        }

        List<string>? pending = null;
        foreach (var root in _watchedRoots)
        {
            if (!TryWatchWrites(root))
            {
                (pending ??= []).Add(root);
            }
        }

        if (pending is null)
        {
            return;
        }

        _pendingWrites = pending.Count;
        _writeRecovery = RetryWritesAsync(pending);
    }

    /// <summary>Retries only the failed roots without blocking the filename worker or requesting a new inventory.</summary>
    /// <param name="pending">Owned list of roots still missing write notifications.</param>
    /// <returns>Completion on recovery or retirement.</returns>
    private async Task RetryWritesAsync(List<string> pending)
    {
        const int InitialDelay = 250;
        const int Multiplier = 2;
        const int MaximumDelay = 60_000;
        var delay = InitialDelay;
        try
        {
            while (pending.Count != 0)
            {
                await Task.Delay(delay, _token).ConfigureAwait(false);
                delay = Math.Min(delay * Multiplier, MaximumDelay);
                for (var index = pending.Count - 1; index >= 0; index--)
                {
                    _token.ThrowIfCancellationRequested();
                    if (!TryWatchWrites(pending[index]))
                    {
                        continue;
                    }

                    pending.RemoveAt(index);
                    _pendingWrites = pending.Count;
                    _ = _wake.Writer.TryWrite(true);
                }
            }
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested)
        {
            // Disposal and overflow retire the whole generation.
        }
    }

    /// <summary>Transfers ownership only after successful activation.</summary>
    /// <param name="root">Directory to monitor.</param>
    /// <returns>Whether write notifications were enabled.</returns>
    private bool TryWatchWrites(string root)
    {
        var watcher = new FileSystemWatcher();
        try
        {
            watcher.Path = root;
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.Size | NotifyFilters.LastWrite;
            watcher.Changed += OnWrite;
            watcher.Error += OnWriteError;
            watcher.EnableRaisingEvents = true;
            Register(watcher);
            return true;
        }
        catch (Exception error) when (Unavailable(error))
        {
            watcher.Dispose();
            return false;
        }
    }

    /// <summary>Registers a watch unless the catalog was closed during creation.</summary>
    /// <param name="watcher">Newly opened watch.</param>
    private void Register(IDisposable watcher)
    {
        lock (_gate)
        {
            if (Retired)
            {
                watcher.Dispose();
                return;
            }

            _watchers.Add(watcher);
        }
    }

    /// <summary>Suppresses both sides of a rename before verifying the new path.</summary>
    /// <param name="oldPath">Previous full filename.</param>
    /// <param name="newPath">Current full filename.</param>
    private void Rename(string oldPath, string newPath)
    {
        lock (_gate)
        {
            EnqueueLocked(oldPath);
            EnqueueLocked(newPath);
        }
    }

    /// <summary>Coalesces a path immediately while keeping the work and retained names bounded.</summary>
    /// <param name="path">Changed full filename.</param>
    private void Enqueue(string path)
    {
        lock (_gate)
        {
            EnqueueLocked(path);
        }
    }

    /// <summary>Records a suppression under the gate shared by both rename endpoints.</summary>
    /// <param name="path">Changed path.</param>
    private void EnqueueLocked(string path)
    {
        if (Retired || IsCache(path))
        {
            return;
        }

        _ = _paths.TryGetValue(path.AsSpan(), out var stored, out _);
        if (!ReservePath(path, stored))
        {
            return;
        }

        var version = _version + 1;
        SetEntry(path, version, false);
        Volatile.Write(ref _version, version);
        _ = _pending.Add(path);
        _ = _wake.Writer.TryWrite(true);
    }

    /// <summary>Charges new paths once and replaces stale spelling in both case-insensitive collections.</summary>
    /// <param name="path">Most recently observed path.</param>
    /// <param name="stored">Previously retained key, if any.</param>
    /// <returns>Whether the caller may insert the path under the same lock.</returns>
    private bool ReservePath(string path, string? stored)
    {
        if (stored is null)
        {
            if (_entries.Count >= _maxEntries || path.Length > _maxCharacters - _characters)
            {
                Fail();
                return false;
            }

            _characters += path.Length;
        }
        else if (stored != path)
        {
            _ = _entries.Remove(stored);
            _ = _pending.Remove(stored);
        }

        return true;
    }

    /// <summary>Requests exactly one rebuild after native overflow or exhausted overlay capacity.</summary>
    private void Fail()
    {
        lock (_gate)
        {
            if (Retired)
            {
                return;
            }

            _partial = true;
            _failed = true;
            Volatile.Write(ref _revision, _revision + 1);
            _stop.Cancel();
            _pending.Clear();
            _notification = Task.Run(NotifyOverflow);
            _ = _wake.Writer.TryComplete();
        }
    }

    /// <summary>Schedules repair without waiting for a slow filesystem call to return.</summary>
    private void NotifyOverflow()
    {
        _overflow();
        _changed();
    }

    /// <summary>Checks a changed file and its parents without resolving links or touching file contents.</summary>
    /// <param name="path">Changed full filename.</param>
    /// <param name="directory">Whether the path is eligible for directory traversal.</param>
    /// <returns>Whether all checked metadata permits displaying the file.</returns>
    private bool Visible(string path, out bool directory)
    {
        directory = false;
        try
        {
            var attributes = _attributes(path);
            if (!DriveScan.Eligible(path, attributes))
            {
                return false;
            }

            directory = (attributes & FileAttributes.Directory) != 0;
            return !directory && ParentsVisible(path);
        }
        catch (Exception error) when (Unavailable(error))
        {
            // Missing, deleted, denied, disconnected, or placeholder paths remain suppression entries.
        }

        return false;
    }

    /// <summary>Verifies every ancestor before reading or exposing a newly entered subtree.</summary>
    /// <param name="path">Candidate under a watched root.</param>
    /// <returns>Whether an eligible path reaches a watched volume.</returns>
    private bool ParentsVisible(string path)
    {
        var parent = Path.GetDirectoryName(path);
        for (var depth = 0; parent is not null && depth < MaximumDepth; depth++)
        {
            var attributes = _attributes(parent);
            if (_watchedRoots.Contains(parent))
            {
                return DriveScan.Eligible(parent, attributes & ~(FileAttributes.Hidden | FileAttributes.System));
            }

            if (!DriveScan.Eligible(parent, attributes))
            {
                return false;
            }

            parent = Path.GetDirectoryName(parent);
        }

        return false;
    }

    /// <summary>Copies a bounded work batch while the caller holds the overlay lock.</summary>
    /// <param name="batch">Reusable paths and versions to verify outside the lock.</param>
    private void TakeBatch(List<KeyValuePair<string, Change>> batch)
    {
        foreach (var path in _pending)
        {
            if (batch.Count == BatchSize)
            {
                break;
            }

            batch.Add(new(path, _entries[path]));
        }
    }

    /// <summary>Publishes metadata only if its path has not changed again.</summary>
    /// <param name="entry">Path and version captured before metadata work.</param>
    private void Verify(in KeyValuePair<string, Change> entry)
    {
        var visible = Visible(entry.Key, out var directory);
        lock (_gate)
        {
            if (ObsoleteLocked(entry.Key, entry.Value.Version))
            {
                return;
            }

            SetEntry(entry.Key, entry.Value.Version, visible);
        }

        if (directory)
        {
            ScanDirectory(entry.Key, entry.Value.Version);
        }
    }

    /// <summary>Copies at most one batch of visible references while the caller owns the gate.</summary>
    /// <param name="query">Required filename fragment.</param>
    /// <param name="cursor">Enumerator valid for the checked revision.</param>
    /// <param name="paths">Caller-owned scratch references.</param>
    /// <param name="count">Matches copied.</param>
    /// <returns>Whether the cursor may still have entries.</returns>
    private bool ReadBatch(string query, ref Dictionary<string, Change>.Enumerator cursor, ref PathBatch paths, out int count)
    {
        count = 0;
        for (var i = 0; i < SearchBatch; i++)
        {
            if (!cursor.MoveNext())
            {
                return false;
            }

            var item = cursor.Current;
            if (!Matches(item, query))
            {
                continue;
            }

            paths[count] = item.Key;
            count++;
        }

        return true;
    }

    /// <summary>Records every mutation so suspended readers never advance an invalid cursor.</summary>
    /// <param name="path">Overlay key.</param>
    /// <param name="version">File event sequence.</param>
    /// <param name="visible">Whether the entry may appear in results.</param>
    private void SetEntry(string path, long version, bool visible)
    {
        Volatile.Write(ref _revision, _revision + 1);
        _entries[path] = (version, visible ? path.Length - Path.GetFileName(path.AsSpan()).Length : -1);
    }

    /// <summary>Filters one row while its ancestors remain stable under the watcher lock.</summary>
    /// <param name="entry">Current row.</param>
    /// <param name="query">Required filename fragment.</param>
    /// <returns>Whether the name is eligible for further filtering.</returns>
    private bool Matches(in KeyValuePair<string, Change> entry, string query) =>
        entry.Value.NameOffset >= 0 && entry.Key.AsSpan(entry.Value.NameOffset).Contains(query.AsSpan(), StringComparison.OrdinalIgnoreCase)
        && !Superseded(entry.Key, entry.Value.Version);

    /// <summary>Checks ancestor suppression records using only bounded in-memory lookups.</summary>
    /// <param name="path">Candidate path.</param>
    /// <param name="version">Last verified version, or minus one for persistent entries.</param>
    /// <returns>Whether a newer ancestor change suppresses this path.</returns>
    private bool Superseded(ReadOnlySpan<char> path, long version)
    {
        var parent = Path.GetDirectoryName(path);
        for (var depth = 0; !parent.IsEmpty && depth < MaximumDepth; depth++)
        {
            if (_paths.TryGetValue(parent, out var entry) && entry.Version > version)
            {
                return true;
            }

            parent = Path.GetDirectoryName(parent);
        }

        return false;
    }

    /// <summary>Skips the gate altogether when no event followed the one being traversed.</summary>
    /// <param name="path">Directory being entered or advanced.</param>
    /// <returns>Whether a newer event owns the directory or an ancestor.</returns>
    private bool DirectoryObsolete(string path)
    {
        var latest = Volatile.Read(ref _version);
        if (latest == _scanVersion || (latest == _confirmedVersion && ReferenceEquals(path, _confirmedDirectory)))
        {
            return false;
        }

        lock (_gate)
        {
            if (ObsoleteLocked(path, _scanVersion))
            {
                return true;
            }

            _confirmedDirectory = path;
            _confirmedVersion = _version;
            return false;
        }
    }

    /// <summary>Checks exact and ancestor versions under the watcher lock.</summary>
    /// <param name="path">Observed path.</param>
    /// <param name="version">Version captured before native work.</param>
    /// <returns>Whether the observation must be discarded.</returns>
    private bool ObsoleteLocked(string path, long version) =>
        Retired || (_version != version && ((_entries.TryGetValue(path, out var entry) && entry.Version > version) || Superseded(path, version)));

    /// <summary>Streams only an entered directory into the same bounded overlay on the worker.</summary>
    /// <param name="path">Changed directory candidate.</param>
    /// <param name="version">Version before traversal started.</param>
    private void ScanDirectory(string path, long version)
    {
        try
        {
            // DriveScan rechecks the directory itself immediately before opening it.
            if (!_watchedRoots.Contains(path) && !ParentsVisible(path))
            {
                return;
            }

            _scanVersion = version;
            foreach (var file in DriveScan.LiveFiles(path, _obsolete, _token))
            {
                if (!RetainScanned(file, version))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested)
        {
            // Retired generations stop between native directory entries.
        }
        catch (Exception error) when (Unavailable(error))
        {
            // Deleted or inaccessible directories retain their ancestor suppression record.
        }
        finally
        {
            _confirmedDirectory = null;
        }
    }

    /// <summary>Retains one streamed file while isolating newer event versions.</summary>
    /// <param name="file">Discovered file.</param>
    /// <param name="version">Traversal event version.</param>
    /// <returns>Whether traversal may continue.</returns>
    private bool RetainScanned(string file, long version)
    {
        lock (_gate)
        {
            if (IsCache(file) || ObsoleteLocked(file, version))
            {
                return true;
            }

            _ = _paths.TryGetValue(file.AsSpan(), out var stored, out _);
            if (!ReservePath(file, stored))
            {
                return false;
            }

            SetEntry(file, version, false);
        }

        var visible = Visible(file, out _);
        PublishScanned(file, version, visible);
        return true;
    }

    /// <summary>Publishes metadata only while its captured event remains current.</summary>
    /// <param name="file">Scanned file.</param>
    /// <param name="version">Captured version.</param>
    /// <param name="visible">Verified metadata visibility.</param>
    private void PublishScanned(string file, long version, bool visible)
    {
        lock (_gate)
        {
            if (!ObsoleteLocked(file, version))
            {
                SetEntry(file, version, visible);
            }
        }
    }

    /// <summary>Identifies excluded cache paths using a directory boundary.</summary>
    /// <param name="path">Full candidate path.</param>
    /// <returns>Whether the candidate belongs to the cache.</returns>
    private bool IsCache(string path) => path.Equals(_cache, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(_cachePrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Per-query scratch references with no heap allocation or retained paths.</summary>
    [InlineArray(SearchBatch)]
    private struct PathBatch
    {
        /// <summary>First reference in the inline buffer.</summary>
        private string _first;
    }
}
