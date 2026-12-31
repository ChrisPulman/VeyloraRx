// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx/VeyloraRx.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AssemblyName=ProfileContent

using System.Diagnostics;
using VeyloraRx;

const int Iterations = 512;

const int Runs = 7;

const int Large = 128 * 1024;

const int Small = 1024;

var output = Console.Out;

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
