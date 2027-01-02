// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using VeyloraRx.Controls;

namespace VeyloraRx;

/// <summary>Serializes playback and capture requests and callback reads on one background COM thread.</summary>
[System.Diagnostics.DebuggerDisplay("Output monitor, closed = {_closed}")]
internal sealed class OutputMonitor : IDisposable
{
    /// <summary>Default device rediscovery interval while Controls is open.</summary>
    private const int RetryMilliseconds = 2_000;

    /// <summary>Prevents disposal racing the final desktop wake.</summary>
    private readonly Lock _shutdown = new();

    /// <summary>Single coalescing wake for both audio notifications and UI requests.</summary>
    private readonly AutoResetEvent _wake = new(false);

    /// <summary>Opens the default multimedia endpoint.</summary>
    private readonly Func<bool, IAudioEndpoint> _open;

    /// <summary>Verifies the current device before a write or refresh.</summary>
    private readonly Func<string, bool, bool> _current;

    /// <summary>UI inbox.</summary>
    private readonly Action<Action> _post;

    /// <summary>UI state receiver.</summary>
    private readonly Action<OutputReading> _display;

    /// <summary>Latest visible controls generation. Null while hidden.</summary>
    private Request? _request;

    /// <summary>Only one UI wake can be pending.</summary>
    private Delivery? _pending;

    /// <summary>Worker shutdown flag.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="OutputMonitor"/> class.</summary>
    /// <param name="open">Device factory.</param>
    /// <param name="current">Default endpoint identity check.</param>
    /// <param name="post">Desktop inbox.</param>
    /// <param name="display">UI receiver.</param>
    internal OutputMonitor(Func<bool, IAudioEndpoint> open, Func<string, bool, bool> current, Action<Action> post, Action<OutputReading> display)
    {
        _open = open;
        _current = current;
        _post = post;
        _display = display;
        Completion = Task.Factory.StartNew(Observe, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Gets the worker lifetime without blocking the window thread on shutdown.</summary>
    internal Task Completion { get; }

    /// <summary>Stops after any active native call returns.</summary>
    public void Dispose()
    {
        lock (_shutdown)
        {
            if (!_closed)
            {
                _closed = true;
                Volatile.Write(ref _request, null);
                Wake();
                _ = ReleaseWakeAsync();
            }
        }
    }

    /// <summary>Starts observation or submits one action against the displayed device.</summary>
    /// <param name="device">Expected endpoint identity for a mutation.</param>
    /// <param name="change">Optional requested step or explicit mute state.</param>
    /// <param name="input">Observe the default capture device.</param>
    internal void RequestOutput(string? device = null, AudioChange? change = null, bool input = false)
    {
        Volatile.Write(ref _request, new(device, change, input));
        Wake();
    }

    /// <summary>Invalidates pending action and presentation before returning from the page transition.</summary>
    internal void Hide()
    {
        if (Interlocked.Exchange(ref _request, null) is not null)
        {
            Wake();
        }
    }

    /// <summary>Signals a change without waiting or invoking COM on the notification thread.</summary>
    internal void Wake() => _ = _wake.Set();

    /// <summary>Reports device loss separately from an access restriction.</summary>
    /// <param name="input">Whether the request targeted capture.</param>
    /// <param name="code">Native HRESULT.</param>
    /// <returns>Unavailable endpoint state.</returns>
    private static OutputReading Unavailable(bool input, int code)
    {
        const int Denied = unchecked((int)0x80070005);
        var notice = input ? "Input unavailable" : "Output unavailable";
        return new(null, 0, false, code == Denied ? "Access denied" : notice);
    }

    /// <summary>Retires a lost or hidden endpoint even if unregistration fails.</summary>
    /// <param name="endpoint">Subscription to release.</param>
    /// <param name="signal">Original receiver.</param>
    private static void Disconnect(ref IAudioEndpoint? endpoint, AudioSignal signal)
    {
        if (endpoint is null)
        {
            return;
        }

        try
        {
            endpoint.Unsubscribe(signal.Pointer);
        }
        catch (Win32Exception error)
        {
            System.Diagnostics.Trace.TraceWarning("Audio endpoint unsubscribe failed ({0})", error.NativeErrorCode);
        }
        finally
        {
            endpoint.Dispose();
            endpoint = null;
        }
    }

    /// <summary>Releases the signal after the final worker wait has returned.</summary>
    /// <returns>Completion of signal cleanup.</returns>
    private async Task ReleaseWakeAsync()
    {
        try
        {
            await Completion.ConfigureAwait(false);
        }
        finally
        {
            _wake.Dispose();
        }
    }

    /// <summary>Releases each subscription on the same worker that registered it.</summary>
    private void Observe()
    {
        using var signal = new AudioSignal(Wake);
        Request? previous = null;
        OutputReading last = default;
        IAudioEndpoint? endpoint = null;
        while (true)
        {
            _ = _wake.WaitOne(previous is null ? Timeout.Infinite : RetryMilliseconds);
            var request = Volatile.Read(ref _request);
            bool closed;
            lock (_shutdown)
            {
                closed = _closed;
            }

            if (closed)
            {
                Disconnect(ref endpoint, signal);
                return;
            }

            if (request is null)
            {
                Disconnect(ref endpoint, signal);
                previous = null;
                continue;
            }

            if (previous is not null && previous.Input != request.Input)
            {
                Disconnect(ref endpoint, signal);
            }

            var fresh = !ReferenceEquals(request, previous);
            var reading = Sample(ref endpoint, signal, request, fresh);
            if (fresh || last != reading)
            {
                Publish(request, reading);
            }

            previous = request;
            last = reading;
        }
    }

    /// <summary>Reads the actual value after a write and never retries a failed mutation.</summary>
    /// <param name="endpoint">Worker-owned subscription.</param>
    /// <param name="signal">Native callback.</param>
    /// <param name="request">Current UI generation.</param>
    /// <param name="fresh">Whether this is its first pass.</param>
    /// <returns>Observed state or an explicit failure.</returns>
    private OutputReading Sample(ref IAudioEndpoint? endpoint, AudioSignal signal, Request request, bool fresh)
    {
        try
        {
            if (endpoint is not null && !_current(endpoint.Id, request.Input))
            {
                Disconnect(ref endpoint, signal);
            }

            endpoint ??= Connect(signal, request.Input);
            string? notice = null;
            if (fresh && request.Change is { } change)
            {
                if (request.Device != endpoint.Id)
                {
                    notice = request.Input ? "Input changed" : "Output changed";
                }
                else if (ReferenceEquals(request, Volatile.Read(ref _request)))
                {
                    endpoint.Apply(change);
                }
            }

            var (percent, muted) = endpoint.Read();
            return new(endpoint.Id, percent, muted, notice);
        }
        catch (Win32Exception error)
        {
            Disconnect(ref endpoint, signal);
            return Unavailable(request.Input, error.NativeErrorCode);
        }
    }

    /// <summary>Acquires the subscription or releases the unregistered endpoint.</summary>
    /// <param name="signal">Borrowed notification receiver.</param>
    /// <param name="input">Whether to subscribe to capture.</param>
    /// <returns>Subscribed endpoint.</returns>
    private IAudioEndpoint Connect(AudioSignal signal, bool input)
    {
        var endpoint = _open(input);
        try
        {
            endpoint.Subscribe(signal.Pointer);
            return endpoint;
        }
        catch (Win32Exception)
        {
            endpoint.Dispose();
            throw;
        }
    }

    /// <summary>Replaces stale queued readings without flooding the desktop.</summary>
    /// <param name="request">Original intent.</param>
    /// <param name="reading">Last confirmed state.</param>
    private void Publish(Request request, OutputReading reading)
    {
        if (Interlocked.Exchange(ref _pending, new(request, reading)) is null)
        {
            _post(Deliver);
        }
    }

    /// <summary>Accepts only a reading for the current page and intent.</summary>
    private void Deliver()
    {
        var value = Interlocked.Exchange(ref _pending, null)!;
        if (ReferenceEquals(value.Request, Volatile.Read(ref _request)))
        {
            _display(value.Reading);
        }
    }

    /// <summary>Unique generation for each user intent.</summary>
    /// <param name="Device">Observed endpoint identity.</param>
    /// <param name="Change">Optional mutation.</param>
    /// <param name="Input">Capture direction for this generation.</param>
    private sealed record Request(string? Device, AudioChange? Change, bool Input);

    /// <summary>Latest available response.</summary>
    /// <param name="Request">Associated intent.</param>
    /// <param name="Reading">Observed endpoint value.</param>
    private sealed record Delivery(Request Request, OutputReading Reading);
}
