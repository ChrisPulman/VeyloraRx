// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AssemblyName=ProfileOverlay

using System.Diagnostics;
using VeyloraRx.Search;

const int Entries = 8192;

const int Characters = 4_194_304;

const int Limit = 60;

const int Rounds = 7;

const int Iterations = 32;

const int Seconds = 30;

const string Root = @"C:\OverlayProbe";

var output = Console.Out;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));

using var signal = new SemaphoreSlim(0);

Action<string> observe = static _ => throw new InvalidOperationException();

using var updates = new DriveUpdates(
    [Root],
    Path.Join(Root, "cache"),
    () => signal.Release(),
    static () => throw new InvalidOperationException(),
    (_, change, _, _) =>
    {
        observe = change;
        return new MemoryStream();
    },
    static path => path == Root ? FileAttributes.Directory : FileAttributes.Normal,
    (Entries, Characters));

await updates.Ready.WaitAsync(timeout.Token);

for (var i = 0; i < Entries; i++)
{
    observe(Path.Join(Root, $"entry{i:D4}.txt"));
}

var ready = new List<string>(Entries);

while (ready.Count < Entries)
{
    await signal.WaitAsync(timeout.Token);
    ready.Clear();
    updates.Find(string.Empty, ready, Entries);
}

foreach (var query in new[] { "absent", "entry8191", "entry" })
{
    var expected = query switch
    {
        "entry" => Limit,
        "absent" => 0,
        _ => 1,
    };
    var paths = new List<string>(Limit);
    Func<string, bool> collect = path =>
    {
        paths.Add(path);
        return paths.Count < Limit;
    };
    foreach (var batched in new[] { false, true })
    {
        var times = new double[Rounds];
        var bytes = new long[Rounds];
        for (var run = -1; run < Rounds; run++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < Iterations; i++)
            {
                paths.Clear();
                if (!batched)
                {
                    updates.Find(query, paths, Limit);
                }
                else if (!updates.Visit(query, collect, static () => false, CancellationToken.None))
                {
                    throw new InvalidDataException("Overlay changed during measurement.");
                }

                if (paths.Count != expected)
                {
                    throw new InvalidDataException("Incorrect filename count.");
                }
            }

            if (run < 0)
            {
                continue;
            }

            times[run] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Iterations;
            bytes[run] = (GC.GetAllocatedBytesForCurrentThread() - before) / Iterations;
        }

        Array.Sort(times);
        Array.Sort(bytes);
        await output.WriteLineAsync($"query={query} batched={batched} median_us={times[Rounds >> 1]:F2} bytes={bytes[Rounds >> 1]}");
    }
}

foreach (var until in new[] { Limit, Entries })
{
    var target = ready[until - 1];
    var seen = 0;
    bool Accept(string path)
    {
        seen++;
        return !path.Equals(target, StringComparison.Ordinal);
    }

    Func<string, bool> accept = Accept;
    foreach (var batched in new[] { false, true })
    {
        var times = new double[Rounds];
        var bytes = new long[Rounds];
        for (var run = -1; run < Rounds; run++)
        {
            var start = Stopwatch.GetTimestamp();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Iterations; i++)
            {
                seen = 0;
                if (batched)
                {
                    if (!updates.Visit(string.Empty, accept, static () => false, CancellationToken.None))
                    {
                        throw new InvalidDataException();
                    }
                }
                else
                {
                    var paths = new List<string>();
                    updates.Find(string.Empty, paths, int.MaxValue);
                    foreach (var path in paths)
                    {
                        if (!accept(path))
                        {
                            break;
                        }
                    }
                }

                if (seen != until)
                {
                    throw new InvalidDataException();
                }
            }

            if (run < 0)
            {
                continue;
            }

            bytes[run] = (GC.GetAllocatedBytesForCurrentThread() - before) / Iterations;
            times[run] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Iterations;
        }

        Array.Sort(times);
        Array.Sort(bytes);
        await output.WriteLineAsync($"entries={Entries} inspected={until} batched={batched} median_us={times[Rounds >> 1]:F2} bytes={bytes[Rounds >> 1]}");
    }
}
