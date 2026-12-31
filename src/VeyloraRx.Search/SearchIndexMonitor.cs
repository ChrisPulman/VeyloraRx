// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Coalesces filesystem changes into bounded root repairs for a caller-owned debounce worker.</summary>
[System.Diagnostics.DebuggerDisplay("SearchIndexMonitor: {Current.Count}")]
public sealed class SearchIndexMonitor : IDisposable
{
    /// <summary>Protects bounded watcher state.</summary>
    private readonly Lock _gate = new();

    /// <summary>Serializes refresh and disposal.</summary>
    private readonly Lock _refreshGate = new();

    /// <summary>Discovery configuration.</summary>
    private readonly SearchIndexOptions _options;

    /// <summary>One transition callback.</summary>
    private readonly Action _changed;

    /// <summary>Reuses one callback across scans serialized by the refresh gate.</summary>
    private readonly Func<bool> _superseded;

    /// <summary>Watcher boundary.</summary>
    private readonly Func<string, Action, Action, IDisposable> _createWatcher;

    /// <summary>At most one watcher per configured root.</summary>
    private readonly Dictionary<string, IDisposable?> _watchers = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Coalesced root changes.</summary>
    private readonly HashSet<string> _pending = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Last complete generation.</summary>
    private SearchIndex _current = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [] });

    /// <summary>Distinguishes a queued refresh from a pending retry for an unavailable watcher.</summary>
    private bool _notified;

    /// <summary>Lifetime flag.</summary>
    private bool _disposed;

    /// <summary>Whether imported applications still require initial discovery.</summary>
    private bool _needsInitialBuild = true;

    /// <summary>Changes whenever an event makes in-progress discovery obsolete.</summary>
    private long _revision;

    /// <summary>Revision at the start of the serialized scan.</summary>
    private long _scanRevision;

    /// <summary>Lets one complete pass publish after a supersession, even under continuous changes.</summary>
    private bool _finishNextScan;

    /// <summary>Lets a supersedable package provider observe invalidation while it is still enumerating.</summary>
    private CancellationTokenSource? _scanCancellation;

    /// <summary>Initializes a new instance of the <see cref="SearchIndexMonitor"/> class. Initial discovery occurs in Refresh.</summary>
    /// <param name="options">Local roots and inventory quotas.</param>
    /// <param name="changed">Signals the first dirty root; schedule one debounced Refresh on a worker.</param>
    public SearchIndexMonitor(SearchIndexOptions options, Action changed)
        : this(options, changed, static (root, dirty, failed) => new IndexWatcher(root, dirty, failed))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SearchIndexMonitor"/> class.</summary>
    /// <param name="options">Discovery options.</param>
    /// <param name="changed">Dirty notification.</param>
    /// <param name="createWatcher">Watcher factory.</param>
    internal SearchIndexMonitor(SearchIndexOptions options, Action changed, Func<string, Action, Action, IDisposable> createWatcher)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInventoryBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxDepth);
        _options = options;
        _superseded = IsSuperseded;
        _changed = changed;
        _createWatcher = createWatcher;
        AddRoots(options.ApplicationRoots);
        AddRoots(options.FileRoots);
    }

    /// <summary>Gets the last complete immutable generation; readers never wait for a repair.</summary>
    public SearchIndex Current => Volatile.Read(ref _current);

    /// <summary>Repairs only dirty roots. Calls serialize; cancellation retains pending work and the last complete generation.</summary>
    /// <param name="cancellationToken">Cancellation of discovery.</param>
    /// <returns>The published generation.</returns>
    public SearchIndex Refresh(CancellationToken cancellationToken)
    {
        lock (_refreshGate)
        {
            string[] roots;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                roots = [.. _pending];
                if (roots.Length == 0 && !_needsInitialBuild)
                {
                    return Current;
                }

                _pending.Clear();
                _notified = false;
                _scanRevision = _revision;
                foreach (var root in roots)
                {
                    StartWatcher(root);
                }

                StartScanCancellation(cancellationToken);
            }

            try
            {
                var replacement = _needsInitialBuild && _options.InstalledApplications is not null
                    ? SearchIndex.Build(_options, _superseded, _scanCancellation?.Token ?? cancellationToken)
                    : Current.Refresh(SelectOptions(roots), roots, cancellationToken, _superseded);
                return Publish(replacement, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                lock (_gate)
                {
                    _pending.UnionWith(roots);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (!IsSuperseded())
                {
                    throw;
                }

                _finishNextScan = true;
                return Current;
            }
            finally
            {
                ClearScanCancellation();
            }
        }
    }

    /// <summary>Explicitly rechecks every configured root, including unavailable roots and failed watchers.</summary>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The repaired generation.</returns>
    public SearchIndex Repair(CancellationToken cancellationToken)
    {
        lock (_refreshGate)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _pending.UnionWith(_watchers.Keys);
                _needsInitialBuild = true;
            }

            return Refresh(cancellationToken);
        }
    }

    /// <summary>Refreshes an installed-app provider without rescanning files or rebuilding unchanged entries.</summary>
    /// <param name="prefix">Target prefix reserved for provider results.</param>
    /// <param name="token">Cancellation of discovery and merging.</param>
    /// <returns>The current immutable inventory.</returns>
    public SearchIndex RefreshApplications(string prefix, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        lock (_refreshGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            if (_needsInitialBuild || _options.InstalledApplications is null)
            {
                return Refresh(token);
            }

            var next = Current.ReplaceApplications(_options, prefix, token);
            if (next is null)
            {
                return Repair(token);
            }

            token.ThrowIfCancellationRequested();
            Volatile.Write(ref _current, next);
            return next;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_refreshGate)
        {
            lock (_gate)
            {
                ClearScanCancellation();
                foreach (var watcher in _watchers.Values)
                {
                    watcher?.Dispose();
                }

                _watchers.Clear();
                _pending.Clear();
                _disposed = true;
            }
        }
    }

    /// <summary>Selects changed discovery roots.</summary>
    /// <param name="configured">Original roots.</param>
    /// <param name="changed">Canonical dirty roots.</param>
    /// <returns>Roots requiring discovery.</returns>
    private static string[] SelectRoots(IReadOnlyList<string> configured, string[] changed)
    {
        var selected = new List<string>();
        foreach (var root in configured)
        {
            if (Array.IndexOf(changed, Canonical(root)) >= 0)
            {
                selected.Add(root);
            }
        }

        return [.. selected];
    }

    /// <summary>Normalizes a directory boundary.</summary>
    /// <param name="root">Configured root.</param>
    /// <returns>Canonical root or an empty sentinel.</returns>
    private static string Canonical(string root) => string.IsNullOrWhiteSpace(root) ? string.Empty : Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

    /// <summary>New events stay pending during a guaranteed forward-progress pass.</summary>
    /// <returns>Whether to abandon this scan at the next safe point.</returns>
    private bool IsSuperseded() => !_finishNextScan && Volatile.Read(ref _revision) != _scanRevision;

    /// <summary>Allocates provider cancellation only for a pass that can be abandoned.</summary>
    /// <param name="cancellationToken">Caller cancellation.</param>
    private void StartScanCancellation(CancellationToken cancellationToken)
    {
        if (_needsInitialBuild && _options.InstalledApplications is not null && !_finishNextScan)
        {
            _scanCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }
    }

    /// <summary>Releases the scan-owned source while invalidation cannot access it.</summary>
    private void ClearScanCancellation()
    {
        lock (_gate)
        {
            _scanCancellation?.Dispose();
            _scanCancellation = null;
        }
    }

    /// <summary>Publishes only if no invalidation raced completion.</summary>
    /// <param name="replacement">Completed scan.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>The last complete current generation.</returns>
    private SearchIndex Publish(SearchIndex replacement, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            IndexBuilder.CheckCancellation(_superseded, cancellationToken);
            _finishNextScan = false;
            Volatile.Write(ref _current, replacement);
            _needsInitialBuild = false;
            return replacement;
        }
    }

    /// <summary>Registers canonical roots without allocating per-event records.</summary>
    /// <param name="roots">Configured roots.</param>
    private void AddRoots(IReadOnlyList<string> roots)
    {
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            var canonical = Canonical(root);
            _ = _watchers.TryAdd(canonical, null);
            _ = _pending.Add(canonical);
        }
    }

    /// <summary>Starts or retries one local watcher.</summary>
    /// <param name="root">Canonical root.</param>
    private void StartWatcher(string root)
    {
        if (_watchers[root] is not null || !Directory.Exists(root))
        {
            return;
        }

        try
        {
            _watchers[root] = _createWatcher(root, () => Invalidate(root, false), () => Invalidate(root, true));
        }
        catch (IOException)
        {
            _ = _pending.Add(root);
        }
        catch (UnauthorizedAccessException)
        {
            _ = _pending.Add(root);
        }
    }

    /// <summary>Coalesces an event or requests recovery after overflow.</summary>
    /// <param name="root">Dirty root.</param>
    /// <param name="failed">Whether the watcher must be recreated.</param>
    private void Invalidate(string root, bool failed)
    {
        bool notify;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (failed)
            {
                _watchers[root]?.Dispose();
                _watchers[root] = null;
            }

            notify = !_notified;
            _notified = true;
            _revision++;
            _ = _pending.Add(root);

            // Mark cancellation now, but run provider callbacks away from the watcher-state lock.
            _ = _scanCancellation?.CancelAsync();
        }

        if (notify)
        {
            _changed();
        }
    }

    /// <summary>Builds a root subset only when running an incremental scan.</summary>
    /// <param name="roots">Canonical roots awaiting refresh.</param>
    /// <returns>Discovery options for the dirty subset.</returns>
    private SearchIndexOptions SelectOptions(string[] roots) => new()
    {
        ApplicationRoots = SelectRoots(_options.ApplicationRoots, roots),
        FileRoots = SelectRoots(_options.FileRoots, roots),
        AdditionalApplications = _options.AdditionalApplications,
        MaxFiles = _options.MaxFiles,
        MaxInventoryBytes = _options.MaxInventoryBytes,
        MaxDepth = _options.MaxDepth,
    };
}
