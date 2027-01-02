// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;
using VeyloraRx.Search;
using VeyloraRx.Shelf;

namespace VeyloraRx;

/// <summary>Serializes folder reads and watches, dropping obsolete requests before they reach the UI.</summary>
[System.Diagnostics.DebuggerDisplay("{_path}")]
internal sealed class FolderFeed
{
    /// <summary>The latest request is sufficient even after watcher overflow.</summary>
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Protects the current user request.</summary>
    private readonly Lock _gate = new();

    /// <summary>Publishes without waiting for the message thread.</summary>
    private readonly Action<long, FolderView> _publish;

    /// <summary>Request generation.</summary>
    private long _revision;

    /// <summary>The empty path lists available volumes.</summary>
    private string _path = string.Empty;

    /// <summary>Current name fragment.</summary>
    private string _filter = string.Empty;

    /// <summary>Selected order.</summary>
    private FolderOrder _order;

    /// <summary>Reverse sort order within folder and file groups.</summary>
    private bool _reverse;

    /// <summary>Whether to show hidden entries.</summary>
    private bool _hidden;

    /// <summary>Invalidation flag independent of filtered requests.</summary>
    private bool _dirty;

    /// <summary>Shared drive index for the current query, if requested.</summary>
    private DriveCatalog? _catalog;

    /// <summary>Cooperative cancellation for long directory reads.</summary>
    private CancellationTokenSource? _scan;

    /// <summary>One discovery shared across all views for each account refresh.</summary>
    private Lazy<Tile[]>? _locations;

    /// <summary>Whether a query or filesystem change needs projection even if roots are unchanged.</summary>
    private bool _project;

    /// <summary>Whether a failed native stream must be replaced before the next scan.</summary>
    private bool _rewatch;

    /// <summary>Whether the current worker is obtaining metadata shared by all projections.</summary>
    private bool _reading;

    /// <summary>Initializes a new instance of the <see cref="FolderFeed"/> class.</summary>
    /// <param name="publish">Delivery callback on the worker.</param>
    internal FolderFeed(Action<long, FolderView> publish) => _publish = publish;

    /// <summary>Gets or sets the optional UI handoff before startup.</summary>
    internal FolderDelivery? Delivery { get; set; }

    /// <summary>Gets the connected volume provider.</summary>
    internal Func<string[]> Roots { get; init; } = DriveScan.Roots;

    /// <summary>Gets or sets the native watch subscription before the worker starts.</summary>
    internal Func<string, Action, Action, IDisposable> Watch { get; set; } = Observe;

    /// <summary>Gets or sets the directory reader before the worker starts.</summary>
    internal Func<string, FolderOrder, bool, int, CancellationToken, FolderSnapshot> Read { get; set; } = FolderSnapshot.Read;

    /// <summary>Subscribes before reading to close the enumeration gap.</summary>
    /// <param name="path">Directory path.</param>
    /// <param name="invalidate">Coalesced change callback.</param>
    /// <param name="failed">Lost or interrupted watch signal.</param>
    /// <returns>Owned subscription.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IDisposable Observe(string path, Action invalidate, Action failed) =>
        Subscribe(new(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes }, invalidate, failed);

    /// <summary>Attaches all notifications before enabling events.</summary>
    /// <param name="watcher">Owned watcher.</param>
    /// <param name="invalidate">Reload signal.</param>
    /// <param name="failed">Lost or interrupted watch signal.</param>
    /// <returns>Subscription.</returns>
    internal static IDisposable Subscribe(FileSystemWatcher watcher, Action invalidate, Action failed)
    {
        FileSystemEventHandler changed = (_, _) => invalidate();
        watcher.Created += changed;
        watcher.Deleted += changed;
        watcher.Renamed += (_, _) => invalidate();
        watcher.Changed += changed;
        watcher.Error += (_, _) => failed();
        try
        {
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch
        {
            watcher.Dispose();
            throw;
        }
    }

    /// <summary>Schedules an account update without invalidating directory metadata.</summary>
    /// <param name="locations">Shared discovery, evaluated only by folder workers.</param>
    internal void SetLocations(Lazy<Tile[]> locations)
    {
        lock (_gate)
        {
            _locations = locations;
            if (_revision != 0)
            {
                _ = _wake.Writer.TryWrite(true);
            }
        }
    }

    /// <summary>Requests a new location, ordering or filter.</summary>
    /// <param name="path">Folder path.</param>
    /// <param name="order">Sort order.</param>
    /// <param name="hidden">Show hidden entries.</param>
    /// <param name="filter">Search term.</param>
    /// <param name="reload">Force a fresh read.</param>
    /// <param name="reverse">Reverse the default order.</param>
    /// <param name="catalog">Search this shared drive catalog instead of filtering a folder.</param>
    /// <returns>Revision that may update the UI.</returns>
    internal long Request(string path, FolderOrder order, bool hidden, string filter, bool reload, bool reverse = false, DriveCatalog? catalog = null)
    {
        lock (_gate)
        {
            _dirty |= reload || path != _path || hidden != _hidden;
            _project = true;
            _path = path;
            _order = order;
            _reverse = reverse;
            _catalog = catalog;
            _hidden = hidden;
            _filter = filter;
            if (_dirty || !_reading)
            {
                _scan?.Cancel();
            }

            _ = _wake.Writer.TryWrite(true);
            return ++_revision;
        }
    }

    /// <summary>Finishes the worker after any queued notification.</summary>
    internal void Stop()
    {
        Delivery?.Retire();
        _ = _wake.Writer.TryComplete();
    }

    /// <summary>Publishes immutable snapshots for the most recent folder request.</summary>
    /// <param name="token">Page lifetime.</param>
    /// <returns>The background pump.</returns>
    internal async Task RunAsync(CancellationToken token)
    {
        Tile[] places = [];
        IDisposable? watcher = null;
        var observed = string.Empty;
        FolderSnapshot? snapshot = null;
        try
        {
            while (await _wake.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                _ = _wake.Reader.TryRead(out _);
                using var scan = CancellationTokenSource.CreateLinkedTokenSource(token);
                var request = Take(scan, ref snapshot, out var update);
                try
                {
                    var roots = update.Locations?.Value ?? [];
                    if (Unchanged(update.Project, roots, places))
                    {
                        continue;
                    }

                    places = roots;
                    UpdateWatch(request.Path, update.Rewatch, ref observed, ref watcher, ref snapshot);

                    PublishView(request, ref snapshot, places, scan.Token);
                }
                catch (OperationCanceledException) when (scan.IsCancellationRequested)
                {
                    continue;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    _publish(request.Revision, new("Folder unavailable", new Tile("Return to drives", "browse", string.Empty)) { Places = places });
                }
                finally
                {
                    lock (_gate)
                    {
                        _scan = null;
                    }
                }
            }
        }
        finally
        {
            watcher?.Dispose();
        }
    }

    /// <summary>Records an external change independently of user navigation.</summary>
    internal void Invalidate()
    {
        lock (_gate)
        {
            ScheduleReload();
        }
    }

    /// <summary>Rejects reads queued before a device change or completed operation while keeping the current filter and order.</summary>
    /// <returns>The first revision allowed to publish after the transfer.</returns>
    internal long SupersedeAndReload()
    {
        lock (_gate)
        {
            _scan?.Cancel();
            ScheduleReload();
            return ++_revision;
        }
    }

    /// <summary>Skips rebuilding the view for a redundant account notification.</summary>
    /// <param name="project">A pending request or folder change.</param>
    /// <param name="roots">Discovered roots.</param>
    /// <param name="places">Previous roots.</param>
    /// <returns>Whether the current view is still valid.</returns>
    private static bool Unchanged(bool project, ReadOnlySpan<Tile> roots, ReadOnlySpan<Tile> places) =>
        !project && roots.SequenceEqual(places);

    /// <summary>Projects the immutable drive cache on the folder worker.</summary>
    /// <param name="catalog">Shared index for the session.</param>
    /// <param name="filter">Filename query.</param>
    /// <param name="places">Current sidebar locations.</param>
    /// <param name="token">Lifetime of the latest request.</param>
    /// <returns>Bounded indexed hits.</returns>
    private static FolderView Indexed(DriveCatalog catalog, string filter, Tile[] places, CancellationToken token)
    {
        var hits = catalog.Search(filter, [], static () => false, token);
        var rows = new Tile[hits.Count];
        for (var index = 0; index < rows.Length; index++)
        {
            var hit = hits[index];
            rows[index] = new(hit.Title, "file", hit.Target) { Metadata = hit.Target };
        }

        return new(catalog.Status, rows) { Places = places, IndexQuery = filter };
    }

    /// <summary>Coalesces invalidations under the feed lock.</summary>
    private void ScheduleReload()
    {
        _dirty = true;
        _project = true;
        _ = _wake.Writer.TryWrite(true);
    }

    /// <summary>Reattaches after a lost stream and discards metadata collected without a subscription.</summary>
    /// <param name="path">Requested path.</param>
    /// <param name="failed">Whether the previous stream failed.</param>
    /// <param name="observed">Successfully observed path.</param>
    /// <param name="watcher">Current lease.</param>
    /// <param name="snapshot">Retained metadata.</param>
    private void UpdateWatch(string path, bool failed, ref string observed, ref IDisposable? watcher, ref FolderSnapshot? snapshot)
    {
        if (!failed && path == observed)
        {
            return;
        }

        watcher?.Dispose();
        watcher = TryWatch(path);
        observed = watcher is null ? string.Empty : path;
        snapshot = null;
    }

    /// <summary>Returns a watcher when supported by the volume.</summary>
    /// <param name="path">Current directory.</param>
    /// <returns>Subscription or null.</returns>
    private IDisposable? TryWatch(string path)
    {
        try
        {
            return path.Length == 0 ? null : Watch(path, Invalidate, WatchFailed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Schedules reattachment on the worker so the native callback never opens a directory.</summary>
    private void WatchFailed()
    {
        lock (_gate)
        {
            _rewatch = true;
            _scan?.Cancel();
            ScheduleReload();
        }
    }

    /// <summary>Captures one consistent request without locking across any IO.</summary>
    /// <param name="scan">Current cancellation source.</param>
    /// <param name="snapshot">Reusable metadata.</param>
    /// <param name="update">Pending work and current account discovery.</param>
    /// <returns>The latest request.</returns>
    private (string Path, FolderOrder Order, bool Hidden, string Filter, long Revision, bool Reverse, DriveCatalog? Catalog) Take(
        CancellationTokenSource scan,
        ref FolderSnapshot? snapshot,
        out (Lazy<Tile[]>? Locations, bool Project, bool Rewatch) update)
    {
        lock (_gate)
        {
            _scan = scan;
            update = (_locations, _project, _rewatch);
            _rewatch = false;
            _project = false;
            if (_dirty)
            {
                snapshot = null;
                _dirty = false;
            }

            _reading = snapshot is null && _path.Length != 0;
            return (_path, _order, _hidden, _filter, _revision, _reverse, _catalog);
        }
    }

    /// <summary>Filters connected drives and local sync roots.</summary>
    /// <param name="filter">Current search text.</param>
    /// <param name="places">Local sync roots.</param>
    /// <returns>Visible locations.</returns>
    private FolderView DriveList(string filter, Tile[] places)
    {
        var drives = Roots();
        var rows = new Tile[drives.Length + places.Length];
        var count = 0;
        foreach (var location in places)
        {
            if (!location.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            rows[count] = location;
            count++;
        }

        var firstDrive = count;
        foreach (var drive in drives)
        {
            if (!drive.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            rows[count] = new(drive, "browse", drive);
            count++;
        }

        Array.Resize(ref rows, count);
        return new("Connected drives   ·   Enter a folder path", rows) { Places = places, FirstDrive = firstDrive };
    }

    /// <summary>Filters a warm snapshot or reads the requested directory.</summary>
    /// <param name="request">Selection at dispatch.</param>
    /// <param name="snapshot">Worker-local metadata.</param>
    /// <param name="places">Local sync roots for this view.</param>
    /// <param name="token">Cancellation.</param>
    private void PublishView(
        (string Path, FolderOrder Order, bool Hidden, string Filter, long Revision, bool Reverse, DriveCatalog? Catalog) request,
        ref FolderSnapshot? snapshot,
        Tile[] places,
        CancellationToken token)
    {
        if (request.Path.Length == 0)
        {
            var view = request.Catalog is { } catalog ? Indexed(catalog, request.Filter, places, token) : DriveList(request.Filter, places);
            _publish(request.Revision, view);
            return;
        }

        if (snapshot is null)
        {
            snapshot = Read(request.Path, request.Order, request.Hidden, FolderSnapshot.DefaultLimit, token);
            lock (_gate)
            {
                _reading = false;
                if (request.Revision != _revision)
                {
                    return;
                }
            }
        }

        snapshot = snapshot.Reorder(request.Order, request.Reverse, token);
        _publish(request.Revision, new(snapshot, request.Filter, token) { Places = places });
    }
}
