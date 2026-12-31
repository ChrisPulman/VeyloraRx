// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace VeyloraRx;

/// <summary>Shares a single outstanding window notification across a burst of worker completions.</summary>
/// <param name="post">Nonblocking window notification.</param>
internal sealed class WorkerInbox(Func<nint, bool> post)
{
    /// <summary>Maximum callbacks per turn of the window loop.</summary>
    private const int BatchSize = 16;

    /// <summary>A notification is pending or being processed.</summary>
    private const int Posted = 1;

    /// <summary>The native queue refused a notification.</summary>
    private const int Retry = 2;

    /// <summary>Callbacks in publication order.</summary>
    private readonly ConcurrentQueue<Action> _pending = new();

    /// <summary>The window receiving notifications, zero outside the worker lifetime.</summary>
    private nint _target;

    /// <summary>Coordinates producers with the single UI consumer.</summary>
    private int _signal;

    /// <summary>Publishes the target and covers work queued during startup.</summary>
    /// <param name="window">Owner window or zero on shutdown.</param>
    internal void Attach(nint window)
    {
        Volatile.Write(ref _target, window);
        if (!_pending.IsEmpty)
        {
            Signal();
        }
    }

    /// <summary>Queues one completion from any worker.</summary>
    /// <param name="action">Owner-thread callback.</param>
    internal void Enqueue(Action action)
    {
        _pending.Enqueue(action);
        Signal();
    }

    /// <summary>Retry after a message leaves a full native queue, even without a timer.</summary>
    internal void RetryPost()
    {
        if (Volatile.Read(ref _signal) == Retry)
        {
            Signal();
        }
    }

    /// <summary>Runs one bounded batch and rechecks for work that arrived during dispatch.</summary>
    internal void Drain()
    {
        try
        {
            for (var count = 0; count < BatchSize && _pending.TryDequeue(out var action); count++)
            {
                action();
            }
        }
        finally
        {
            // Publish idle before checking the queue so a racing producer cannot lose its wakeup.
            _ = Interlocked.Exchange(ref _signal, 0);
            if (!_pending.IsEmpty)
            {
                Signal();
            }
        }
    }

    /// <summary>Only the first producer posts until the owner drains the batch.</summary>
    private void Signal()
    {
        var target = Volatile.Read(ref _target);
        if (target != 0 && Interlocked.Exchange(ref _signal, Posted) != Posted && !post(target))
        {
            Volatile.Write(ref _signal, Retry);
        }
    }
}
