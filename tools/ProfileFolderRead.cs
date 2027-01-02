// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Shelf/VeyloraRx.Shelf.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using VeyloraRx.Shelf;

using VeyloraRx.Tools.Files;

ProfileFolderRead.Run(args);

namespace VeyloraRx.Tools.Files
{
    /// <summary>Measures folder reads without creating fixtures or printing paths.</summary>
    internal static class ProfileFolderRead
    {
        /// <summary>Reports cold and warm managed allocation and scan times.</summary>
        /// <param name="args">Optional existing directory.</param>
        /// <exception cref="InvalidOperationException">Entry count changed during sampling.</exception>
        internal static void Run(string[] args)
        {
            const int Small = 16;
            const int Boundary = 256;
            const int Medium = 1024;
            const int Large = 4096;
            const int Half = 2;
            const double Percentile = 0.95;
            const int Passes = 31;
            const int Warmup = 3;
            var output = Console.Out;
            using var process = Process.GetCurrentProcess();
            var directory = args.Length == 0 ? Environment.SystemDirectory : Path.GetFullPath(args[0]);
            output.WriteLine($"dynamic={RuntimeFeature.IsDynamicCodeSupported} passes={Passes} itemBytes={Unsafe.SizeOf<FolderItem>()}");
            output.WriteLine("limit rows truncated firstBytes warmBytes medianUs p95Us privateBytes peakWorkingSet");
            foreach (var limit in new[] { Small, Boundary, Boundary + 1, Medium, Large, FolderSnapshot.DefaultLimit })
            {
                var initial = GC.GetAllocatedBytesForCurrentThread();
                var first = FolderSnapshot.Read(directory, FolderOrder.Name, true, limit, CancellationToken.None);
                var cold = GC.GetAllocatedBytesForCurrentThread() - initial;
                for (var i = 0; i < Warmup; i++)
                {
                    _ = FolderSnapshot.Read(directory, FolderOrder.Name, true, limit, CancellationToken.None);
                }

                var ticks = new long[Passes];
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < Passes; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    var snapshot = FolderSnapshot.Read(directory, FolderOrder.Name, true, limit, CancellationToken.None);
                    ticks[i] = Stopwatch.GetTimestamp() - start;
                    if (snapshot.Count != first.Count || snapshot.Truncated != first.Truncated)
                    {
                        throw new InvalidOperationException("Directory size changed during the sample.");
                    }
                }

                var allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / Passes;
                Array.Sort(ticks);
                var median = Stopwatch.GetElapsedTime(0, ticks[Passes / Half]).TotalMicroseconds;
                var p95 = Stopwatch.GetElapsedTime(0, ticks[(int)Math.Ceiling(Percentile * Passes) - 1]).TotalMicroseconds;
                process.Refresh();
                output.WriteLine($"{limit} {first.Count} {first.Truncated} {cold} {allocated} {median:F1} {p95:F1} {process.PrivateMemorySize64} {process.PeakWorkingSet64}");
            }
        }
    }
}
