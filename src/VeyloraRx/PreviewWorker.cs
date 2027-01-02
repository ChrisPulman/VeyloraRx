// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;

namespace VeyloraRx;

/// <summary>Serializes native thumbnail calls without blocking the input thread.</summary>
/// <param name="destination">Hidden popup owned by the panel thread.</param>
/// <param name="show">Compositor operation. A zero source withdraws the registration.</param>
/// <param name="release">Final disposal on the worker.</param>
/// <param name="enqueue">Posts a completion to the desktop inbox.</param>
/// <param name="present">Revalidates the window and presents it on the UI thread.</param>
internal sealed class PreviewWorker(
    nint destination,
    Func<nint, nint, DisplayBounds, DisplayBounds> show,
    Action release,
    Action<Action> enqueue,
    Action<DisplayBounds> present) : IDisposable, IThreadPoolWorkItem
{
    /// <summary>Protects the latest request. Never held over a compositor call.</summary>
    private readonly Lock _gate = new();

    /// <summary>Source handle or zero to hide.</summary>
    private nint _source;

    /// <summary>Available area in the panel.</summary>
    private DisplayBounds _area;

    /// <summary>Most recent completed placement, invalidated on any replacement.</summary>
    private DisplayBounds _ready;

    /// <summary>Single cached callback for all completions.</summary>
    private Action? _notify;

    /// <summary>Whether the queue already owns a notification.</summary>
    private bool _posted;

    /// <summary>Whether the single worker is scheduled or active.</summary>
    private bool _running;

    /// <summary>Whether the latest request supersedes the active operation.</summary>
    private bool _pending;

    /// <summary>Terminal request to release resources on the worker.</summary>
    private bool _stopping;

    /// <summary>Gets whether the worker has finished native processing and has no pending request.</summary>
    internal bool IsIdle
    {
        get
        {
            lock (_gate)
            {
                return !_running;
            }
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Schedule(0, default, true);

    /// <inheritdoc/>
    void IThreadPoolWorkItem.Execute()
    {
        while (true)
        {
            nint source;
            DisplayBounds area;
            bool stopping;
            lock (_gate)
            {
                source = _source;
                area = _area;
                stopping = _stopping;
                _pending = false;
            }

            if (stopping)
            {
                release();
                lock (_gate)
                {
                    _running = false;
                }

                return;
            }

            var result = show(destination, source, area);
            lock (_gate)
            {
                if (_pending)
                {
                    continue;
                }

                _running = false;
                _ready = result;
                if (result == default || _posted)
                {
                    return;
                }

                _posted = true;
                _notify ??= Publish;
            }

            enqueue(_notify);
            return;
        }
    }

    /// <summary>Replaces the pending request after the UI has hidden the popup.</summary>
    /// <param name="source">Source HWND, or zero to withdraw.</param>
    /// <param name="area">Available area within the panel.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Request(nint source, DisplayBounds area) => Schedule(source, area, false);

    /// <summary>Updates the latest request and starts a worker only when idle.</summary>
    /// <param name="source">Source handle.</param>
    /// <param name="area">Panel placement.</param>
    /// <param name="stop">Whether to release the presenter.</param>
    private void Schedule(nint source, DisplayBounds area, bool stop)
    {
        lock (_gate)
        {
            if (_stopping)
            {
                return;
            }

            _ready = default;
            _stopping = stop;
            _source = source;
            _area = area;
            _pending = true;
            if (_running)
            {
                return;
            }

            _running = true;
        }

        _ = ThreadPool.UnsafeQueueUserWorkItem(this, false);
    }

    /// <summary>Consumes only a result that still matches the current UI request.</summary>
    private void Publish()
    {
        DisplayBounds ready;
        lock (_gate)
        {
            _posted = false;
            ready = _ready;
        }

        if (ready != default)
        {
            present(ready);
        }
    }
}
