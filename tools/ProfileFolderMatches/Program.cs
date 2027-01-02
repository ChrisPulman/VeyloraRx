// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using VeyloraRx.Shelf;

const int Limit = 100_000;

const int Narrow = 30_000;

const int Stride = 3;

Measure(Narrow, Stride);

Measure(Limit, Stride);

Measure(Limit, 1);

static void Measure(int size, int stride)
{
    const int HalfDivisor = 2;
    const int Warmups = 20;
    const int Passes = 201;
    const int Step = 127;
    var rows = new int[size / stride];
    for (var index = 0; index < rows.Length; index++)
    {
        rows[index] = index * stride;
    }

    var build = new long[Passes];
    var read = new long[Passes];
    long bytes = 0;
    for (var pass = -Warmups; pass < Passes; pass++)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        var matches = new FolderMatches(rows);
        var ready = Stopwatch.GetTimestamp();
        long sum = 0;
        for (var index = 0; index < matches.Count; index++)
        {
            sum += matches[index];
        }

        var end = Stopwatch.GetTimestamp();
        if (pass >= 0)
        {
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            build[pass] = ready - start;
            read[pass] = end - ready;
        }

        if (sum != (long)rows.Length * rows[^1] / HalfDivisor)
        {
            throw new InvalidOperationException("Incorrect projection sum.");
        }

        for (var index = 0; index < rows.Length; index += Step)
        {
            if (matches.IndexOf(rows[index]) != index)
            {
                throw new InvalidOperationException("Incorrect reverse lookup.");
            }
        }
    }

    Array.Sort(build);
    Array.Sort(read);
    var output = Console.Out;
    output.WriteLine($"{size} rows, stride {stride}: {bytes / Passes} bytes, median build {Stopwatch.GetElapsedTime(0, build[Passes / HalfDivisor]).TotalMicroseconds:F2} us");
    output.WriteLine($"Median forward scan {Stopwatch.GetElapsedTime(0, read[Passes / HalfDivisor]).TotalMicroseconds:F2} us");
}
