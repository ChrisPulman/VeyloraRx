// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace VeyloraRx;

/// <summary>Shares one live directory subscription per exact path across the desktop's file lists.</summary>
/// <param name="observe">Starts an observation with separate change and error callbacks.</param>
internal sealed class FolderWatchHub(Func<string, Action, Action, IDisposable> observe)
{
    /// <summary>Protects membership only. Native opens, disposal and callbacks run outside this lock.</summary>
    private readonly Lock _gate = new();

    /// <summary>Ordinal matching preserves distinct directories on case-sensitive volumes.</summary>
    private readonly Dictionary<string, Observation> _active = [with(StringComparer.Ordinal)];

    /// <summary>Registers before activation so a change during the first read cannot get lost.</summary>
    /// <param name="path">Directory to observe.</param>
    /// <param name="changed">Schedule a fresh projection.</param>
    /// <param name="failed">Schedule a replacement subscription and full read.</param>
    /// <returns>An independent lease on the native observation.</returns>
    internal IDisposable Subscribe(string path, Action changed, Action failed)
    {
        var key = Path.TrimEndingDirectorySeparator(path);
        Observation entry;
        IDisposable subscription;
        lock (_gate)
        {
            ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_active, key, out _);
            entry = slot ??= new(key);
            subscription = entry.Changes.Subscribe(lost => (lost ? failed : changed)());
        }

        var lease = new Lease(this, entry, subscription);
        try
        {
            entry.Start(this, observe);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Detaches a broken generation before notifying subscribers.</summary>
    /// <param name="entry">Source generation.</param>
    /// <param name="failed">Whether the native stream lost events or stopped.</param>
    private void Notify(Observation entry, bool failed)
    {
        lock (entry.Delivery)
        {
            lock (_gate)
            {
                if (entry.Retired)
                {
                    return;
                }

                if (failed)
                {
                    Retire(entry);
                }
            }

            entry.Changes.OnNext(failed);
        }
    }

    /// <summary>Removes one subscriber and releases the native watcher after the final departure.</summary>
    /// <param name="entry">Leased generation.</param>
    /// <param name="subscription">Signal subscription owned by this list.</param>
    private void Release(Observation entry, IDisposable subscription)
    {
        lock (_gate)
        {
            subscription.Dispose();
            if (entry.Changes.HasObservers)
            {
                return;
            }

            if (!entry.Retired)
            {
                Retire(entry);
            }
        }

        entry.Dispose();
    }

    /// <summary>Removes the active generation while holding the membership lock.</summary>
    /// <param name="entry">Live observation.</param>
    private void Retire(Observation entry)
    {
        entry.Retired = true;
        _ = _active.Remove(entry.Path);
    }

    /// <summary>One subscription generation with independent activation for each path.</summary>
    /// <param name="path">Directory to observe.</param>
    private sealed class Observation(string path) : IDisposable
    {
        /// <summary>Serializes opening this directory without blocking unrelated subscriptions.</summary>
        private readonly Lock _activation = new();

        /// <summary>Gets the exact subscribed path.</summary>
        internal string Path { get; } = path;

        /// <summary>Gets the shared native subscription.</summary>
        internal IDisposable? Watcher { get; private set; }

        /// <summary>Gets the hot change stream. True signals that the native stream was lost.</summary>
        internal Signal<bool> Changes { get; } = new();

        /// <summary>Gets the per-directory gate serializing signal delivery and final disposal.</summary>
        internal Lock Delivery { get; } = new();

        /// <summary>Gets or sets a value indicating whether this generation has stopped accepting subscriptions.</summary>
        internal bool Retired { get; set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            lock (Delivery)
            {
                Changes.Dispose();
            }

            Watcher?.Dispose();
        }

        /// <summary>Opens the native watcher once while subscribers hold their own leases.</summary>
        /// <param name="hub">Subscription owner.</param>
        /// <param name="start">Watcher factory.</param>
        internal void Start(FolderWatchHub hub, Func<string, Action, Action, IDisposable> start)
        {
            lock (_activation)
            {
                Watcher ??= start(Path, () => hub.Notify(this, false), () => hub.Notify(this, true));
            }
        }
    }

    /// <summary>One worker's subscription to a single generation.</summary>
    /// <param name="hub">Subscription owner.</param>
    /// <param name="entry">Leased generation.</param>
    /// <param name="subscription">Subscription to the shared directory signal.</param>
    private sealed class Lease(FolderWatchHub hub, Observation entry, IDisposable subscription) : IDisposable
    {
        /// <summary>Prevents a second removal of the same subscriber.</summary>
        private int _disposed;

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                hub.Release(entry, subscription);
            }
        }
    }
}
