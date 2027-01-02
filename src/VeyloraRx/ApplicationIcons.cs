// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Owns a UI-thread icon cache. Only the worker calls into other processes or the shell.</summary>
[DebuggerDisplay("Cached icons = {_entries.Count}")]
internal sealed class ApplicationIcons : IDisposable, IThreadPoolWorkItem
{
    /// <summary>Upper bound for retained icons and queued requests combined.</summary>
    private const int Limit = 128;

    /// <summary>Two generations of 16,384 bits share a four KiB history budget.</summary>
    private const int HistoryWords = 512;

    /// <summary>Number of evictions before retiring the older generation.</summary>
    private const int GenerationSize = 8192;

    /// <summary>Refreshes icons for updated files and windows on a subsequent draw.</summary>
    private const int Lifetime = 120_000;

    /// <summary>Backs off after a missing or inaccessible icon.</summary>
    private const int Retry = 15_000;

    /// <summary>Serializes publication with UI eviction, never discovery.</summary>
    private readonly Lock _gate = new();

    /// <summary>Retains the most recently drawn entries first.</summary>
    private readonly LinkedList<Entry> _recent = [];

    /// <summary>Indexes pending and completed requests by source lifetime and pixel size.</summary>
    private readonly Dictionary<Identity, LinkedListNode<Entry>> _entries = [];

    /// <summary>Detached storage with no paths, window snapshots or native handles.</summary>
    private readonly LinkedList<Entry> _unused = [];

    /// <summary>Loads owned copies on the worker.</summary>
    private readonly Func<WindowItem?, string, int, ApplicationIcon?> _load;

    /// <summary>Posts a coalesced notification without waiting for the UI.</summary>
    private readonly Action _ready;

    /// <summary>Approximate eviction membership affects victim choice only.</summary>
    private uint[] _current = new uint[HistoryWords];

    /// <summary>Previous generation keeps scan hints across rollover.</summary>
    private uint[] _previous = new uint[HistoryWords];

    /// <summary>Number of evictions recorded since the last rollover.</summary>
    private int _recorded;

    /// <summary>Most recently drawn pending request in the same eviction list.</summary>
    private LinkedListNode<Entry>? _next;

    /// <summary>Tracks the preceding eviction across hits from another window's working set.</summary>
    private bool _revisited;

    /// <summary>Limits concurrency to one shell lookup at a time.</summary>
    private bool _running;

    /// <summary>Signals that a shortcut can now join the correct dock group.</summary>
    private int _groupsChanged;

    /// <summary>Stops new work during window teardown.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ApplicationIcons"/> class.</summary>
    /// <param name="load">The icon lookup boundary.</param>
    /// <param name="ready">The nonblocking notification target.</param>
    internal ApplicationIcons(Func<WindowItem?, string, int, ApplicationIcon?> load, Action ready)
    {
        _load = load;
        _ready = ready;
    }

    /// <summary>Gets a value indicating whether one new request would evict an existing entry.</summary>
    internal bool AtCapacity
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count == Limit;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            ClearEntries();
        }
    }

    /// <inheritdoc/>
    void IThreadPoolWorkItem.Execute()
    {
        while (Take() is { } work)
        {
            var entry = work.Value;
            ApplicationIcon? icon = null;
            string? executable = null;
            try
            {
                if (entry.Key.Pixels == 0)
                {
                    executable = ResolveShortcut(entry.Key.Path);
                }
                else
                {
                    icon = _load(entry.Window, entry.Key.Path, entry.Key.Pixels);
                }
            }
            catch (Exception error)
            {
                Trace.TraceWarning("Application icon lookup failed ({0})", error.HResult);
            }

            lock (_gate)
            {
                if (work.List is null)
                {
                    icon?.Dispose();
                    continue;
                }

                entry.Window = null;
                entry.Icon = icon;
                entry.Executable = executable;
                if (!string.IsNullOrEmpty(executable))
                {
                    Volatile.Write(ref _groupsChanged, 1);
                }

                var found = icon is not null || !string.IsNullOrEmpty(executable);
                entry.Expires = Environment.TickCount64 + (found ? Lifetime : Retry);
                if (found)
                {
                    _ready();
                }
            }
        }
    }

    /// <summary>Reads only shortcuts on fixed local storage without traversing links.</summary>
    /// <param name="path">The pin supplied by the user.</param>
    /// <returns>Empty when no unambiguous local executable is available.</returns>
    internal static string ResolveShortcut(string path) => ApplicationIconApi.IsLocalPath(path) ? ShortcutIcon.ExecutableTarget(path) : string.Empty;

    /// <summary>Returns a borrowed handle for this paint only. A miss schedules discovery.</summary>
    /// <param name="window">The owning window when available.</param>
    /// <param name="path">The application, shortcut or file target.</param>
    /// <param name="pixels">The physical icon size.</param>
    /// <param name="now">The current monotonic clock reading.</param>
    /// <param name="version">Existing folder metadata for an eligible thumbnail.</param>
    /// <param name="fileOnly">Whether this request belongs exclusively to a file browser.</param>
    /// <returns>A cached handle or null for the fallback symbol.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ApplicationIcon? Get(WindowItem? window, string path, int pixels, long now, (long Modified, long Size) version = default, bool fileOnly = false) =>
        Find(window, path, pixels, now, version, fileOnly)?.Icon;

    /// <summary>Reads a published icon without scheduling, evicting or promoting entries during a completion paint.</summary>
    /// <param name="window">The application identity, if present.</param>
    /// <param name="path">The file or application path.</param>
    /// <param name="pixels">Physical icon size.</param>
    /// <param name="version">Metadata from the visible folder snapshot.</param>
    /// <param name="fileOnly">Whether this request belongs exclusively to a file browser.</param>
    /// <returns>A borrowed handle for the current paint, or null for fallback artwork.</returns>
    internal ApplicationIcon? Peek(WindowItem? window, string path, int pixels, (long Modified, long Size) version = default, bool fileOnly = false)
    {
        var key = KeyFor(window, path, pixels, version);
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var node))
            {
                return null;
            }

            node.Value.FileOnly &= fileOnly;
            return node.Value.Icon;
        }
    }

    /// <summary>Consumes a batch of resolved dock pins.</summary>
    /// <returns>Whether the dock needs to regroup.</returns>
    internal bool ConsumeGroupChanges() => Interlocked.Exchange(ref _groupsChanged, 0) != 0;

    /// <summary>Uses a size-independent metadata entry for each pinned shortcut.</summary>
    /// <param name="path">The original shortcut.</param>
    /// <returns>A cached identity, or null until resolved.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? Executable(string path) => Find(null, path, 0, Environment.TickCount64)?.Executable;

    /// <summary>Retries only immediate cached file previews on an explicit folder refresh.</summary>
    /// <param name="directory">Open directory, or empty for a virtual list.</param>
    internal void RefreshImages(string directory)
    {
        if (directory.Length == 0)
        {
            return;
        }

        var folder = Path.TrimEndingDirectorySeparator(directory.AsSpan());
        lock (_gate)
        {
            ResetHistory();
            var node = _recent.First;
            while (node is not null)
            {
                var next = node.Next;
                var key = node.Value.Key;
                var path = key.Path.AsSpan();
                if (CachedThumbnail.Eligible(Path.GetExtension(path), default, key.Pixels)
                    && Path.GetDirectoryName(path).Equals(folder, StringComparison.OrdinalIgnoreCase))
                {
                    Retire(node);
                }

                node = next;
            }
        }
    }

    /// <summary>Detaches outstanding work and releases images unique to file views after the last browser closes.</summary>
    internal void ReleaseFileIcons()
    {
        lock (_gate)
        {
            var node = _recent.First;
            while (node is not null)
            {
                var next = node.Next;
                if (node.Value.FileOnly)
                {
                    Retire(node);
                }

                node = next;
            }
        }
    }

    /// <summary>Releases session-specific data and detaches any in-flight lookup.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            ClearEntries();
        }
    }

    /// <summary>Shares the identity between demand lookups and completion paints.</summary>
    /// <param name="window">Owner of an application icon.</param>
    /// <param name="path">Target path.</param>
    /// <param name="pixels">Physical icon size.</param>
    /// <param name="version">Current file metadata.</param>
    /// <returns>Exact process or file identity.</returns>
    private static Identity KeyFor(WindowItem? window, string path, int pixels, (long Modified, long Size) version) =>
        window is null
            ? new Identity(path, pixels, 0, 0, 0, 0, version)
            : new Identity(path, pixels, window.Handle, window.ProcessId, window.ProcessStartTime, window.ThreadId, default);

    /// <summary>Tests both halves of an identity hash against one generation.</summary>
    /// <param name="history">One generation of eviction hints.</param>
    /// <param name="hash">Full identity hash.</param>
    /// <returns>Whether both hints are present.</returns>
    private static bool Seen(uint[] history, int hash)
    {
        const int Half = 16;
        const int Shift = 5;
        const int Mask = HistoryWords - 1;
        var high = hash >> Half;
        return (history[(hash >> Shift) & Mask] & (1U << hash)) != 0
            && (history[(high >> Shift) & Mask] & (1U << high)) != 0;
    }

    /// <summary>Records two bit positions without retaining any path or icon data.</summary>
    /// <param name="hash">Evicted identity hash.</param>
    private void Record(int hash)
    {
        const int Half = 16;
        const int Shift = 5;
        const int Mask = HistoryWords - 1;
        if (_recorded == GenerationSize)
        {
            (_previous, _current) = (_current, _previous);
            Array.Clear(_current);
            _recorded = 0;
        }

        var high = hash >> Half;
        _current[(hash >> Shift) & Mask] |= 1U << hash;
        _current[(high >> Shift) & Mask] |= 1U << high;
        _recorded++;
    }

    /// <summary>Finds a cached lookup or queues it on the bounded discovery worker.</summary>
    /// <param name="window">The window identity for a live task.</param>
    /// <param name="path">The application or shortcut path.</param>
    /// <param name="pixels">The icon size, or zero for a shortcut target.</param>
    /// <param name="now">The monotonic clock.</param>
    /// <param name="version">Thumbnail version from the displayed snapshot.</param>
    /// <param name="fileOnly">Whether this request belongs exclusively to a file browser.</param>
    /// <returns>A cached entry, or null on a miss.</returns>
    private Entry? Find(WindowItem? window, string path, int pixels, long now, (long Modified, long Size) version = default, bool fileOnly = false)
    {
        var key = KeyFor(window, path, pixels, version);
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (_entries.TryGetValue(key, out var node))
            {
                if (node.Value.Expires > now)
                {
                    node.Value.FileOnly &= fileOnly;
                    if (node != _recent.First)
                    {
                        _recent.Remove(node);
                        _recent.AddFirst(node);
                        if (node.Value.Pending)
                        {
                            _next = node;
                        }
                    }

                    return node.Value;
                }

                Remove(node);
            }

            if (_entries.Count == Limit)
            {
                node = Victim(key);
                Remove(node);
            }

            _next = Enqueue(node, key, window);
            _next.Value.FileOnly = fileOnly;
            _entries.Add(key, _next);
            if (!_running)
            {
                _running = ThreadPool.UnsafeQueueUserWorkItem(this, false);
            }

            return null;
        }
    }

    /// <summary>Interrupts sequential eviction of the next visible item on repeated scans.</summary>
    /// <param name="key">Incoming identity.</param>
    /// <returns>The normal tail or a completed image outside the newest group.</returns>
    private LinkedListNode<Entry> Victim(in Identity key)
    {
        const int Protected = 16;
        var incoming = key.GetHashCode();
        var recent = Seen(_current, incoming) || Seen(_previous, incoming);
        var victim = _recent.Last!;
        if (_revisited && recent)
        {
            var candidate = _recent.First!;
            for (var index = 0; index < Protected; index++)
            {
                candidate = candidate.Next!;
            }

            if (candidate.Value.Icon is not null)
            {
                victim = candidate;
            }
        }

        _revisited = recent;
        Record(victim.Value.Key.GetHashCode());
        return victim;
    }

    /// <summary>Reuses retired storage unless a worker still owns the detached node.</summary>
    /// <param name="node">Expired or displaced entry.</param>
    /// <param name="key">New cache identity.</param>
    /// <param name="window">Application snapshot for discovery.</param>
    /// <returns>The newly queued request.</returns>
    private LinkedListNode<Entry> Enqueue(LinkedListNode<Entry>? node, in Identity key, WindowItem? window)
    {
        if (node is null && _unused.First is { } spare)
        {
            _unused.RemoveFirst();
            node = spare;
        }

        // A worker publishes through the original node. Never reattach one it has taken.
        if (node is null || (!node.Value.Pending && node.Value.Expires == long.MaxValue))
        {
            return _recent.AddFirst(new Entry(key, window));
        }

        var entry = node.Value;
        entry.Key = key;
        entry.Window = window;
        entry.Icon = null;
        entry.Executable = null;
        entry.Expires = long.MaxValue;
        entry.Pending = true;
        _recent.AddFirst(node);
        return node;
    }

    /// <summary>Discards scan hints across explicit folder refresh and desktop teardown.</summary>
    private void ResetHistory()
    {
        Array.Clear(_current);
        Array.Clear(_previous);
        _recorded = 0;
        _revisited = false;
    }

    /// <summary>Chooses recent visible work first. Evicted requests disappear before dispatch.</summary>
    /// <returns>The next lookup, or null when idle.</returns>
    private LinkedListNode<Entry>? Take()
    {
        lock (_gate)
        {
            if (_next is { } node)
            {
                node.Value.Pending = false;
                Advance(node.Next);
                return node;
            }

            _running = false;
            return null;
        }
    }

    /// <summary>Skips completed entries once when draining a batch, without a second queue.</summary>
    /// <param name="candidate">First older entry after the request just taken or evicted.</param>
    private void Advance(LinkedListNode<Entry>? candidate)
    {
        while (candidate is { Value.Pending: false })
        {
            candidate = candidate.Next;
        }

        _next = candidate;
    }

    /// <summary>Reclaims storage on refresh or close, leaving worker-owned nodes detached.</summary>
    /// <param name="node">Browser entry to retire.</param>
    private void Retire(LinkedListNode<Entry> node)
    {
        Remove(node);
        var entry = node.Value;
        if (!entry.Pending && entry.Expires == long.MaxValue)
        {
            return;
        }

        entry.Key = default;
        entry.Icon = null;
        entry.Window = null;
        entry.Executable = null;
        entry.FileOnly = false;
        _unused.AddFirst(node);
    }

    /// <summary>Removes an expired or displaced image on its owning thread.</summary>
    /// <param name="node">The entry to retire.</param>
    private void Remove(LinkedListNode<Entry> node)
    {
        if (_next == node)
        {
            Advance(node.Next);
        }

        _ = _entries.Remove(node.Value.Key);
        _recent.Remove(node);
        node.Value.Icon?.Dispose();
    }

    /// <summary>Clears completed images and the bounded work list under the gate.</summary>
    private void ClearEntries()
    {
        foreach (var entry in _recent)
        {
            entry.Icon?.Dispose();
        }

        ResetHistory();
        _next = null;
        _unused.Clear();
        _recent.Clear();
        _entries.Clear();
    }

    /// <summary>Distinguishes recycled window handles without depending on mutable titles.</summary>
    /// <param name="Path">The file identity.</param>
    /// <param name="Pixels">Requested device pixels.</param>
    /// <param name="Handle">The owner window.</param>
    /// <param name="Process">The owner process.</param>
    /// <param name="Started">The process lifetime stamp.</param>
    /// <param name="Thread">The window thread.</param>
    /// <param name="Version">Image content identity from the folder snapshot.</param>
    private readonly record struct Identity(string Path, int Pixels, long Handle, uint Process, long Started, uint Thread, (long Modified, long Size) Version);

    /// <summary>Holds one pending request or one completed result, including a cached failure.</summary>
    /// <param name="key">The cache identity.</param>
    /// <param name="window">A snapshot needed only during loading.</param>
    private sealed class Entry(Identity key, WindowItem? window)
    {
        /// <summary>Gets or sets the request identity.</summary>
        internal Identity Key { get; set; } = key;

        /// <summary>Gets or sets the source for discovery.</summary>
        internal WindowItem? Window { get; set; } = window;

        /// <summary>Gets or sets a value indicating whether only file browsers requested this path.</summary>
        internal bool FileOnly { get; set; }

        /// <summary>Gets or sets a value indicating whether discovery has yet to start.</summary>
        internal bool Pending { get; set; } = true;

        /// <summary>Gets or sets the monotonic expiration date.</summary>
        internal long Expires { get; set; } = long.MaxValue;

        /// <summary>Gets or sets the shortcut identity for grouping, never for launching.</summary>
        internal string? Executable { get; set; }

        /// <summary>Gets or sets the owned result.</summary>
        internal ApplicationIcon? Icon { get; set; }
    }
}
