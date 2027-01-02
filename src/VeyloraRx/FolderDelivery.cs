// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Queues one reusable UI callback for the newest complete snapshot from a single folder worker.</summary>
internal sealed class FolderDelivery
{
    /// <summary>Protects publication against dequeue and retirement.</summary>
    private readonly Lock _gate = new();

    /// <summary>Owning desktop queue.</summary>
    private readonly Action<Action> _enqueue;

    /// <summary>Reused across bursts.</summary>
    private readonly Action _drain;

    /// <summary>Released on the UI thread when the browser closes.</summary>
    private Action<long, FolderView>? _publish;

    /// <summary>Latest complete projection, or null if no message is pending.</summary>
    private FolderView? _pending;

    /// <summary>Request revision belonging to the pending projection.</summary>
    private long _revision;

    /// <summary>Initializes a new instance of the <see cref="FolderDelivery"/> class.</summary>
    /// <param name="enqueue">Thread-safe UI queue.</param>
    /// <param name="publish">UI callback with final navigation checks.</param>
    internal FolderDelivery(Action<Action> enqueue, Action<long, FolderView> publish)
    {
        _enqueue = enqueue;
        _publish = publish;
        _drain = Drain;
    }

    /// <summary>Replaces an undelivered snapshot without growing the UI queue.</summary>
    /// <param name="revision">Navigation generation.</param>
    /// <param name="view">Full replacement view.</param>
    internal void Post(long revision, FolderView view)
    {
        lock (_gate)
        {
            if (_publish is null)
            {
                return;
            }

            var queued = _pending is not null;
            _pending = view;
            _revision = revision;
            if (queued)
            {
                return;
            }
        }

        _enqueue(_drain);
    }

    /// <summary>Disconnects the window and drops pending data before the next UI turn.</summary>
    internal void Retire()
    {
        lock (_gate)
        {
            _publish = null;
            _pending = null;
        }
    }

    /// <summary>Takes the current pair before invoking UI work so a subsequent change can queue immediately.</summary>
    private void Drain()
    {
        FolderView? view;
        long revision;
        lock (_gate)
        {
            view = _pending;
            revision = _revision;
            _pending = null;
        }

        _publish?.Invoke(revision, view!);
    }
}
