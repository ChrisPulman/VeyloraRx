// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:project ../src/VeyloraRx.Shelf/VeyloraRx.Shelf.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx.Search;
using VeyloraRx.Shelf;
using VeyloraRx.Tools.Files;

await ProfileFiles.RunAsync();

namespace VeyloraRx.Tools.Files
{
    /// <summary>Repeatable Native AOT diagnostics over synthetic and owned temporary files.</summary>
    internal static class ProfileFiles
    {
        /// <summary>Total synthetic filename inventory.</summary>
        private const int EntryCount = 180_000;

        /// <summary>Maximum packed page entry count.</summary>
        private const int PageSize = 4_096;

        /// <summary>Measured filename and filter repetitions.</summary>
        private const int QueryPasses = 100;

        /// <summary>Untimed synchronous operation repetitions.</summary>
        private const int Warmups = 10;

        /// <summary>Bounded filename result count.</summary>
        private const int ResultLimit = 50;

        /// <summary>Actual files created in the owned temporary folder.</summary>
        private const int FolderFiles = 1_000;

        /// <summary>Measured directory enumeration repetitions.</summary>
        private const int FolderPasses = 30;

        /// <summary>Measured warm persistent cache reopen repetitions.</summary>
        private const int CachePasses = 12;

        /// <summary>Untimed persistent cache reopen repetitions.</summary>
        private const int CacheWarmups = 2;

        /// <summary>Distinct shared directory prefixes in each page.</summary>
        private const int DirectoryCount = 16;

        /// <summary>Distinct extensions in the actual file corpus.</summary>
        private const int ExtensionCount = 2;

        /// <summary>Nearest-rank median fraction.</summary>
        private const double MedianRank = 0.50;

        /// <summary>Nearest-rank upper percentile fraction.</summary>
        private const double P95Rank = 0.95;

        /// <summary>The diagnostic result destination.</summary>
        private static readonly TextWriter Output = Console.Out;

        /// <summary>Runs isolated file diagnostics and removes its owned workspace.</summary>
        /// <returns>Completion of the diagnostic run.</returns>
        internal static async Task RunAsync()
        {
            var temporary = Directory.CreateTempSubdirectory("VeyloraRx-file-profile-").FullName;

            try
            {
                Log($"Windows {Environment.OSVersion.Version}, {RuntimeInformation.ProcessArchitecture}, "
                    + $"processors {Environment.ProcessorCount}, dynamic code {RuntimeFeature.IsDynamicCodeSupported}");
                Log($"Corpus {EntryCount:N0} synthetic filenames, {PageSize:N0} entries/page, {DirectoryCount} repeated directory names/page, limit {ResultLimit}; no drive enumeration.");
                Log("Percentiles use nearest rank; warmups and setup excluded. Managed allocation excludes native memory. Timings are observations, not pass/fail budgets.");

                var root = Path.Combine(temporary, "SyntheticDrive");
                var pages = ProfilePacked(root);
                await ProfileCacheAsync(temporary, root, pages);
                ProfileFolder(temporary);
                Log("Validation passed: query counts, complete persisted page bytes/order, loaded page counts/ownership, and folder/filter counts. Temp workspace deleted on exit.");
                Log("Limitations: one local machine, warm filesystem cache, synthetic filename distribution, no live drive scans, and no cold-storage/production workload claims.");
            }
            finally
            {
                Directory.Delete(temporary, true);
            }
        }

        /// <summary>Measures packed storage and filename queries.</summary>
        /// <param name="root">Synthetic path root.</param>
        /// <returns>The immutable synthetic pages.</returns>
        private static DrivePage[] ProfilePacked(string root)
        {
            const string EarlyPrefix = "Entry000";
            var retainedBefore = GC.GetTotalMemory(true);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var pages = CreatePages(root);
            var buildTime = Stopwatch.GetElapsedTime(start);
            var buildAllocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var retained = GC.GetTotalMemory(true) - retainedBefore;
            long packedBytes = 0;
            foreach (var page in pages)
            {
                packedBytes += page.Data.Length;
            }

            Log($"Pack including synthetic path creation: {buildTime.TotalMilliseconds:F3} ms, allocated {buildAllocated:N0} B; {pages.Length} pages, "
                + $"retained packed buffers {packedBytes:N0} B ({(double)packedBytes / EntryCount:F2} B/entry), managed retained delta {retained:N0} B.");

            ProfileQuery(pages, "unique full filename near end", "Entry179999.txt", 1);
            ProfileQuery(pages, "early filename prefix", EarlyPrefix, ResultLimit);
            ProfileQuery(pages, "absent filename", "Missing", 0);
            ProfileQuery(pages, "directory name excluded", "RepeatedDirectory", 0);
            var earlier = new List<string>(ResultLimit);
            pages[0].Search(EarlyPrefix, earlier, ResultLimit);
            ProfileQuery(pages, "past 50 earlier matches", EarlyPrefix, ResultLimit, earlier);
            ProfileQuery(pages, "all hits already returned", "Entry000000.txt", 0, earlier);
            return pages;
        }

        /// <summary>Measures durable publication and warm opening.</summary>
        /// <param name="temporary">Owned temporary workspace.</param>
        /// <param name="root">Synthetic path root.</param>
        /// <param name="pages">Immutable packed pages.</param>
        /// <returns>Completion of cache profiling.</returns>
        private static async Task ProfileCacheAsync(string temporary, string root, DrivePage[] pages)
        {
            long packedBytes = 0;
            foreach (var page in pages)
            {
                packedBytes += page.Data.Length;
            }

            var databasePath = Path.Combine(temporary, "profile.dbrx");
            var before = GC.GetTotalAllocatedBytes(true);
            var start = Stopwatch.GetTimestamp();
            var cache = await DriveCache.OpenAsync(databasePath, CancellationToken.None);
            Log($"Cache new OpenAsync: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms, process managed allocation {GC.GetTotalAllocatedBytes(true) - before:N0} B.");
            try
            {
                before = GC.GetTotalAllocatedBytes(true);
                start = Stopwatch.GetTimestamp();
                await cache.ReplacePagesAsync(root, pages, CancellationToken.None);
                Log($"Cache ReplacePagesAsync: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms, process managed allocation {GC.GetTotalAllocatedBytes(true) - before:N0} B.");
                ValidateBuffers(cache, root, pages);
            }
            finally
            {
                start = Stopwatch.GetTimestamp();
                await cache.DisposeAsync();
                Log($"Cache checkpoint/dispose after write: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3} ms; persisted file {new FileInfo(databasePath).Length:N0} B.");
            }

            await ProfileReopenCacheAsync(databasePath, root, pages, packedBytes);
        }

        /// <summary>Measures opening and loading an existing immutable generation.</summary>
        /// <param name="databasePath">Persisted temporary cache path.</param>
        /// <param name="root">Synthetic path root.</param>
        /// <param name="pages">Original immutable pages.</param>
        /// <param name="packedBytes">Expected byte total.</param>
        /// <returns>Completion of repeated warm cache profiling.</returns>
        private static async Task ProfileReopenCacheAsync(string databasePath, string root, DrivePage[] pages, long packedBytes)
        {
            var openTimes = new double[CachePasses];
            var readTimes = new double[CachePasses];
            long openAllocated = 0;
            long readAllocated = 0;
            for (var pass = -CacheWarmups; pass < CachePasses; pass++)
            {
                var before = GC.GetTotalAllocatedBytes(true);
                var start = Stopwatch.GetTimestamp();
                await using var reopened = await DriveCache.OpenAsync(databasePath, CancellationToken.None);
                var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var allocated = GC.GetTotalAllocatedBytes(true) - before;
                if (pass >= 0)
                {
                    openTimes[pass] = elapsed;
                    openAllocated += allocated;
                }

                before = GC.GetTotalAllocatedBytes(true);
                start = Stopwatch.GetTimestamp();
                var loaded = ReadAndLoad(reopened, root);
                elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                allocated = GC.GetTotalAllocatedBytes(true) - before;
                if (pass >= 0)
                {
                    readTimes[pass] = elapsed;
                    readAllocated += allocated;
                }

                ValidatePages(loaded, packedBytes);
                ValidateBuffers(reopened, root, pages);
                GC.KeepAlive(loaded);
            }

            Report("Cache warm reopen OpenAsync (OS cache not flushed)", openTimes, openAllocated, "process B/pass");
            Report("Cache ReadPages + DrivePage.Load validation", readTimes, readAllocated, "process B/pass");
        }

        /// <summary>Measures real directory enumeration, sorting, and filtering.</summary>
        /// <param name="temporary">Owned temporary workspace.</param>
        /// <exception cref="InvalidOperationException">The snapshot is incomplete.</exception>
        private static void ProfileFolder(string temporary)
        {
            var folder = Directory.CreateDirectory(Path.Combine(temporary, "RealFiles")).FullName;
            var contents = new byte[FolderFiles];
            var timestamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (var i = 0; i < FolderFiles; i++)
            {
                var path = Path.Combine(folder, $"Sample{i:D4}{(i % ExtensionCount == 0 ? ".txt" : ".log")}");
                File.WriteAllBytes(path, contents.AsSpan(0, i));
                File.SetLastWriteTimeUtc(path, timestamp.AddSeconds(i));
            }

            Log($"Folder corpus {FolderFiles:N0} actual files, alternating .txt/.log, sizes 0..{FolderFiles - 1} B, deterministic timestamps; creation excluded.");
            FolderOrder[] orders = [FolderOrder.Name, FolderOrder.Modified, FolderOrder.Size, FolderOrder.Type];
            foreach (var order in orders)
            {
                var times = new double[FolderPasses];
                long allocated = 0;
                for (var pass = -Warmups; pass < FolderPasses; pass++)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var start = Stopwatch.GetTimestamp();
                    var snapshot = FolderSnapshot.Read(folder, order, CancellationToken.None);
                    var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (snapshot.Count != FolderFiles || snapshot.Truncated)
                    {
                        throw new InvalidOperationException("The disposable folder snapshot is incomplete.");
                    }

                    if (pass >= 0)
                    {
                        times[pass] = elapsed;
                        allocated += bytes;
                    }

                    GC.KeepAlive(snapshot);
                }

                Report($"FolderSnapshot.Read enumeration + {order} sort", times, allocated, "B/pass");
            }

            var filterSnapshot = FolderSnapshot.Read(folder, FolderOrder.Name, CancellationToken.None);
            ProfileFilter(filterSnapshot, ".txt", FolderFiles / ExtensionCount);
            ProfileFilter(filterSnapshot, "absent", 0);
        }

        /// <summary>Measures a filename query with a reused destination list.</summary>
        /// <param name="pages">Immutable packed corpus.</param>
        /// <param name="label">Reported query case.</param>
        /// <param name="query">Filename substring.</param>
        /// <param name="expected">Expected result count.</param>
        /// <param name="earlier">Optional paths already present in the personal results.</param>
        /// <exception cref="InvalidOperationException">A query returned an unexpected count.</exception>
        private static void ProfileQuery(DrivePage[] pages, string label, string query, int expected, List<string>? earlier = null)
        {
            var matches = new List<string>(ResultLimit);
            var seen = earlier is null ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var times = new double[QueryPasses];
            long allocated = 0;
            for (var pass = -Warmups; pass < QueryPasses; pass++)
            {
                matches.Clear();
                seen?.Clear();
                if (earlier is not null)
                {
                    seen?.UnionWith(earlier);
                }

                var allocationStart = GC.GetAllocatedBytesForCurrentThread();
                var timer = Stopwatch.GetTimestamp();
                foreach (var page in pages)
                {
                    page.Search(query, matches, ResultLimit, seen, null);
                    if (matches.Count == ResultLimit)
                    {
                        break;
                    }
                }

                var elapsed = Stopwatch.GetElapsedTime(timer).TotalMilliseconds;
                var bytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                if (matches.Count != expected)
                {
                    throw new InvalidOperationException($"Query '{query}' returned {matches.Count}, expected {expected}.");
                }

                if (pass < 0)
                {
                    continue;
                }

                times[pass] = elapsed;
                allocated += bytes;
            }

            Report($"DrivePage.Search {label} ({expected} matches)", times, allocated, "B/query; reusable result list, returned path strings included");
        }

        /// <summary>Measures filtering an existing metadata snapshot.</summary>
        /// <param name="filterSnapshot">Immutable directory snapshot.</param>
        /// <param name="query">Filename substring.</param>
        /// <param name="expected">Expected result count.</param>
        /// <exception cref="InvalidOperationException">A filter returned an unexpected count.</exception>
        private static void ProfileFilter(FolderSnapshot filterSnapshot, string query, int expected)
        {
            var times = new double[QueryPasses];
            long allocated = 0;
            for (var pass = -Warmups; pass < QueryPasses; pass++)
            {
                var allocationStart = GC.GetAllocatedBytesForCurrentThread();
                var timer = Stopwatch.GetTimestamp();
                var matches = filterSnapshot.Filter(query);
                var elapsed = Stopwatch.GetElapsedTime(timer).TotalMilliseconds;
                var bytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                if (matches.Length != expected)
                {
                    throw new InvalidOperationException("Folder filter returned an unexpected result count.");
                }

                if (pass >= 0)
                {
                    times[pass] = elapsed;
                    allocated += bytes;
                }

                GC.KeepAlive(matches);
            }

            Report($"FolderSnapshot.Filter '{query}' ({expected} hits)", times, allocated, "B/query");
        }

        /// <summary>Creates synthetic paths with repeated directory prefixes.</summary>
        /// <param name="root">Synthetic path root.</param>
        /// <returns>The packed pages.</returns>
        private static DrivePage[] CreatePages(string root)
        {
            var result = new DrivePage[(EntryCount + PageSize - 1) / PageSize];
            for (var pageIndex = 0; pageIndex < result.Length; pageIndex++)
            {
                var offset = pageIndex * PageSize;
                var paths = new string[Math.Min(PageSize, EntryCount - offset)];
                for (var i = 0; i < paths.Length; i++)
                {
                    paths[i] = Path.Combine(root, $"RepeatedDirectory{i % DirectoryCount:D2}", $"Entry{offset + i:D6}.txt");
                }

                result[pageIndex] = DrivePage.Create(paths);
            }

            return result;
        }

        /// <summary>Validates immutable cache buffers without mutating them.</summary>
        /// <param name="cache">Open persistent cache.</param>
        /// <param name="root">Synthetic path root.</param>
        /// <returns>The loaded packed pages.</returns>
        /// <exception cref="InvalidOperationException">Loading copied a cache buffer.</exception>
        private static DrivePage[] ReadAndLoad(DriveCache cache, string root)
        {
            var pages = new List<DrivePage>();
            foreach (var buffer in cache.ReadPages(root))
            {
                var page = DrivePage.Load(buffer, root);
                if (!ReferenceEquals(page.Data, buffer))
                {
                    throw new InvalidOperationException("DrivePage.Load copied a cache-owned buffer.");
                }

                pages.Add(page);
            }

            return pages.ToArray();
        }

        /// <summary>Checks complete page bytes and persistence order.</summary>
        /// <param name="cache">Open persistent cache.</param>
        /// <param name="root">Synthetic path root.</param>
        /// <param name="expected">Original immutable pages.</param>
        /// <exception cref="InvalidOperationException">A persisted page differs or is missing.</exception>
        private static void ValidateBuffers(DriveCache cache, string root, DrivePage[] expected)
        {
            var index = 0;
            foreach (var buffer in cache.ReadPages(root))
            {
                if (index == expected.Length || !buffer.AsSpan().SequenceEqual(expected[index].Data))
                {
                    throw new InvalidOperationException("Persisted cache pages differ from the complete input generation.");
                }

                index++;
            }

            if (index != expected.Length)
            {
                throw new InvalidOperationException("Persisted cache page count differs from the input generation.");
            }
        }

        /// <summary>Checks loaded entry and byte totals.</summary>
        /// <param name="pages">Loaded immutable pages.</param>
        /// <param name="expectedBytes">Original packed byte total.</param>
        /// <exception cref="InvalidOperationException">Loaded page totals differ.</exception>
        private static void ValidatePages(DrivePage[] pages, long expectedBytes)
        {
            var count = 0;
            long bytes = 0;
            foreach (var page in pages)
            {
                count += page.Count;
                bytes += page.Data.Length;
            }

            if (count != EntryCount || bytes != expectedBytes)
            {
                throw new InvalidOperationException("Loaded cache generation is incomplete.");
            }
        }

        /// <summary>Reports nearest-rank percentiles and mean allocation.</summary>
        /// <param name="label">Reported operation.</param>
        /// <param name="times">Measured durations in milliseconds.</param>
        /// <param name="allocated">Total measured managed allocation.</param>
        /// <param name="unit">Allocation accounting description.</param>
        private static void Report(string label, double[] times, long allocated, string unit)
        {
            Array.Sort(times);
            var median = times[(int)Math.Ceiling(times.Length * MedianRank) - 1];
            var p95 = times[(int)Math.Ceiling(times.Length * P95Rank) - 1];
            Log($"{label}: {times.Length} passes, p50 {median:F3} ms, p95 {p95:F3} ms, allocated {allocated / times.Length:N0} {unit}.");
        }

        /// <summary>Writes one diagnostic result to standard output.</summary>
        /// <param name="message">Formatted result.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Log(string message) => Output.WriteLine(message);
    }
}
