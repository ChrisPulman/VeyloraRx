// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx/VeyloraRx.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AssemblyName=ProfileContent

using System.Diagnostics;
using VeyloraRx;
using VeyloraRx.Shelf;

const int Iterations = 512;

const int Runs = 7;

const int Large = 128 * 1024;

const int Small = 1024;

var output = Console.Out;

if (args is ["--folder-paths"])
{
    MeasureFolderPaths(output, @"path:Folder\report ext:txt", true);
    MeasureFolderPaths(output, @"path:Folder\other ext:txt", false);
    MeasureFolderPaths(output, "size:>100 content:absent", false);
    return;
}

var folder = Directory.CreateTempSubdirectory("VeyloraRx-Content-");

foreach (var size in new[] { Small, Large })
{
    var path = Path.Combine(folder.FullName, $"{size}.txt");
    File.WriteAllText(path, $"{new string('x', size)} FIRST δεύτερο THIRD");
    foreach (var expression in new[] { "content:first", "content:third content:δεύτερο content:first" })
    {
        var query = FileQuery.Parse(expression)!;
        if (!query.Matches(path, CancellationToken.None))
        {
            throw new InvalidDataException(expression);
        }

        var elapsed = new double[Runs];
        var bytes = new long[Runs];
        for (var run = 0; run < Runs; run++)
        {
            var start = Stopwatch.GetTimestamp();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Iterations; i++)
            {
                if (!query.Matches(path, CancellationToken.None))
                {
                    throw new InvalidDataException(expression);
                }
            }

            bytes[run] = (GC.GetAllocatedBytesForCurrentThread() - before) / Iterations;
            elapsed[run] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Iterations;
        }

        Array.Sort(elapsed);
        Array.Sort(bytes);
        output.WriteLine($"{size} {expression} median_us={elapsed[Runs >> 1]:F2} bytes={bytes[Runs >> 1]}");
    }
}

static void MeasureFolderPaths(TextWriter writer, string expression, bool expected)
{
    const int Rows = 100_000;
    const int Size = 42;
    const string Parent = @"C:\Projects\Folder";
    var item = new FolderItem("report.txt", false, Size, 0);
    var query = FileQuery.Parse(expression)!;
    var times = new double[Runs];
    var bytes = new long[Runs];
    for (var pass = -1; pass < Runs; pass++)
    {
        var matched = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var index = 0; index < Rows; index++)
        {
            if (query.MatchesFolder(Parent, item, CancellationToken.None))
            {
                matched++;
            }
        }

        if (matched != (expected ? Rows : 0))
        {
            throw new InvalidDataException(expression);
        }

        if (pass < 0)
        {
            continue;
        }

        times[pass] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        bytes[pass] = GC.GetAllocatedBytesForCurrentThread() - before;
    }

    Array.Sort(times);
    Array.Sort(bytes);
    writer.WriteLine($"{expression} rows={Rows} median_ms={times[Runs >> 1]:F2} bytes={bytes[Runs >> 1]}");
}
