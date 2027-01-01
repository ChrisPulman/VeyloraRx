// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Shares numeric progress with the desktop without passing pointers or file names through messages.</summary>
/// <param name="token">Transfer lifetime.</param>
/// <param name="window">Desktop message target, or zero for a non-interactive operation.</param>
internal sealed class TransferMeter(CancellationToken token, nint window = 0)
{
    /// <summary>Requests a read of the current transfer on the desktop thread.</summary>
    internal const uint Changed = 0x8009;

    /// <summary>Bounds message traffic to eight updates per second.</summary>
    private const int Interval = 125;

    /// <summary>Bytes processed across streams and selected files.</summary>
    private long _bytes;

    /// <summary>Successfully processed top-level selections.</summary>
    private int _completed;

    /// <summary>Earliest time to request another paint.</summary>
    private long _next;

    /// <summary>One outstanding wakeup at most, even during a UI stall.</summary>
    private int _pending;

    /// <summary>Gets the cancellation signal shared with the native copy callback.</summary>
    internal CancellationToken Token { get; } = token;

    /// <summary>Gets the private staging leaf shared by a copy batch or ZIP operation.</summary>
    internal string? StagingName { get; init; }

    /// <summary>Publishes the size of one completed copy or compression block.</summary>
    /// <param name="bytes">Processed input bytes.</param>
    internal void Advance(long bytes)
    {
        _ = Interlocked.Add(ref _bytes, bytes);
        Notify(Environment.TickCount64);
    }

    /// <summary>Records one completed top-level selection.</summary>
    internal void CompleteItem()
    {
        _ = Interlocked.Increment(ref _completed);
        Notify(Environment.TickCount64);
    }

    /// <summary>Consumes the wakeup before reading counters so a later update can signal again.</summary>
    /// <returns>Completed selections and processed bytes.</returns>
    internal (int Completed, long Bytes) Read()
    {
        _ = Interlocked.Exchange(ref _pending, 0);
        return (Volatile.Read(ref _completed), Volatile.Read(ref _bytes));
    }

    /// <summary>Coalesces updates without invoking application delegates from unmanaged code.</summary>
    /// <param name="now">Monotonic time in milliseconds.</param>
    internal void Notify(long now)
    {
        if (window == 0 || now < Volatile.Read(ref _next) || Interlocked.Exchange(ref _pending, 1) != 0)
        {
            return;
        }

        Volatile.Write(ref _next, now + Interval);
        if (NativeMethods.PostMessageW(window, Changed, 0, 0) == 0)
        {
            Volatile.Write(ref _pending, 0);
        }
    }
}
