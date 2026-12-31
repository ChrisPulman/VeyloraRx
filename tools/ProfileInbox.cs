#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../src/VeyloraRx/WorkerInbox.cs
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AllowUnsafeBlocks=true

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx;
using VeyloraRx.Tools.Inbox;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("Publish this probe with Native AOT.");
}

const int Burst = 1024;

const int Samples = 101;

const int Batch = 16;

const int Warmup = 10;

const int P50 = 50;

const int P95 = 95;

const int P99 = 99;

var output = Console.Out;

var thread = (nint)NativeMethods.Current();

var inbox = new WorkerInbox(NativeMethods.Post);

inbox.Attach(thread);

var original = new ConcurrentQueue<Action>();

var delivered = 0;

Action callback = () => delivered++;

_ = NativeMethods.Take();

foreach (var size in new[] { 1, Batch, Burst })
{
    foreach (var coalesced in new[] { false, true })
    {
        var times = new double[Samples];
        long bytes = 0;
        var messages = 0;
        for (var sample = -Warmup; sample < Samples; sample++)
        {
            delivered = 0;
            messages = 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var index = 0; index < size; index++)
            {
                if (coalesced)
                {
                    inbox.Enqueue(callback);
                }
                else
                {
                    original.Enqueue(callback);
                    _ = NativeMethods.Post(thread);
                }
            }

            while (NativeMethods.Take())
            {
                messages++;
                if (coalesced)
                {
                    inbox.Drain();
                    continue;
                }

                for (var index = 0; index < Batch && original.TryDequeue(out var action); index++)
                {
                    action();
                }
            }

            var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (delivered != size)
            {
                throw new InvalidOperationException("Incomplete dispatch.");
            }

            if (sample < 0)
            {
                continue;
            }

            times[sample] = elapsed;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(times);
        output.WriteLine($"burst={size} coalesced={coalesced} messages={messages} bytes={bytes} p50_us={times[P50]:F2} p95_us={times[P95]:F2} p99_us={times[P99]:F2}");
    }
}

namespace VeyloraRx.Tools.Inbox
{
    /// <summary>Posts private messages exclusively to the probe thread.</summary>
    internal static partial class NativeMethods
    {
        /// <summary>Private queue message.</summary>
        private const uint Wake = 0x8055;

        /// <summary>Gets the calling thread ID.</summary>
        /// <returns>Native thread ID.</returns>
        [LibraryImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial uint Current();

        /// <summary>Signals the benchmark thread.</summary>
        /// <param name="thread">Thread ID.</param>
        /// <returns>Whether the post succeeded.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool Post(nint thread) => PostThreadMessage((uint)thread, Wake, 0, 0) != 0;

        /// <summary>Removes a single benchmark message.</summary>
        /// <returns>Whether a message was removed.</returns>
        internal static unsafe bool Take()
        {
            const int Capacity = 64;
            byte* message = stackalloc byte[Capacity];
            return PeekMessage(message, -1, Wake, Wake, 1) != 0;
        }

        /// <summary>Posts to a thread queue.</summary>
        /// <param name="thread">Thread ID.</param>
        /// <param name="message">Message ID.</param>
        /// <param name="word">First payload.</param>
        /// <param name="data">Second payload.</param>
        /// <returns>Nonzero on success.</returns>
        [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int PostThreadMessage(uint thread, uint message, nuint word, nint data);

        /// <summary>Reads from the current thread queue.</summary>
        /// <param name="buffer">Storage for MSG.</param>
        /// <param name="window">Window filter.</param>
        /// <param name="first">First message ID.</param>
        /// <param name="last">Last message ID.</param>
        /// <param name="remove">Removal flags.</param>
        /// <returns>Nonzero for a matching message.</returns>
        [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static unsafe partial int PeekMessage(byte* buffer, nint window, uint first, uint last, uint remove);
    }
}
