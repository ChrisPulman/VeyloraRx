// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Resolves only requested sync rows on a bounded serial worker. Windows posts the repaint.</summary>
internal sealed class SyncBadges : IThreadPoolWorkItem
{
    /// <summary>Bounds outstanding requests and cached metadata per active folder.</summary>
    private const int Capacity = 256;

    /// <summary>Protects visible slot replacement without holding a lock across a Shell call.</summary>
    private readonly Lock _gate = new();

    /// <summary>Rows requested by the current viewport.</summary>
    private readonly Slot[] _slots = new Slot[Capacity];

    /// <summary>Each slot can be queued only once.</summary>
    private readonly Queue<int> _pending = new();

    /// <summary>Notify the desktop through the existing coalesced icon message.</summary>
    private readonly Action _ready;

    /// <summary>Whether a worker owns this queue.</summary>
    private bool _running;

    /// <summary>Initializes a new instance of the <see cref="SyncBadges"/> class.</summary>
    /// <param name="ready">UI invalidation request.</param>
    internal SyncBadges(Action ready) => _ready = ready;

    /// <summary>Gets the provider metadata reader.</summary>
    internal Func<string, (uint Transfer, uint Placeholder)> Read { get; init; } = ShellSync.Read;

    /// <inheritdoc/>
    void IThreadPoolWorkItem.Execute()
    {
        while (true)
        {
            int index;
            Slot item;
            lock (_gate)
            {
                if (!_pending.TryDequeue(out index))
                {
                    _running = false;
                    return;
                }

                _slots[index].Queued = false;
                item = _slots[index];
            }

            var data = Read(item.Path);
            var state = SyncState.Resolve(item.Attributes, data.Transfer, data.Placeholder);
            lock (_gate)
            {
                ref var slot = ref _slots[index];
                if (slot.Path == item.Path && slot.Mark != state)
                {
                    slot.Mark = state;
                    _ready();
                }
            }
        }
    }

    /// <summary>Returns cached state immediately and schedules a missing lookup.</summary>
    /// <param name="index">Visible row.</param>
    /// <param name="path">File or folder.</param>
    /// <param name="attributes">Directory enumeration metadata.</param>
    /// <returns>The best available state.</returns>
    internal SyncMark Get(int index, string path, FileAttributes attributes)
    {
        var key = index % Capacity;
        lock (_gate)
        {
            ref var slot = ref _slots[key];
            if (slot.Path != path)
            {
                slot.Path = path;
                slot.Attributes = attributes;
                slot.Mark = SyncState.Resolve(attributes, 0, 0);
                if (!slot.Queued)
                {
                    slot.Queued = true;
                    _pending.Enqueue(key);
                }

                if (!_running)
                {
                    _running = true;
                    _ = ThreadPool.UnsafeQueueUserWorkItem(this, false);
                }
            }

            return slot.Mark;
        }
    }

    /// <summary>Drops remaining reads when the view or window is replaced.</summary>
    internal void Retire()
    {
        lock (_gate)
        {
            _pending.Clear();
        }
    }

    /// <summary>Mutable slot under the worker gate.</summary>
    private struct Slot
    {
        /// <summary>Gets or sets the local path.</summary>
        internal string Path { get; set; }

        /// <summary>Gets or sets enumeration attributes.</summary>
        internal FileAttributes Attributes { get; set; }

        /// <summary>Gets or sets the current state.</summary>
        internal SyncMark Mark { get; set; }

        /// <summary>Gets or sets a value indicating whether the worker has a pending lookup.</summary>
        internal bool Queued { get; set; }
    }
}
