// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using VeyloraRx.Search;

const int EntryCount = 200_000;

const int Passes = 100;

const int Warmups = 10;

const int P95 = 94;

const int Median = 49;

const int PatternCount = 8;

const int BudgetPattern = 2;

const int ReportPattern = 3;

const int AccentedPattern = 4;

const int CjkPattern = 5;

const int ImagePattern = 6;

var output = Console.Out;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var representative = Array.IndexOf(args, "--representative") >= 0;

var apps = new SearchResult[EntryCount];

for (var i = 0; i < apps.Length; i++)
{
    var title = representative ? (i % PatternCount) switch
    {
        0 => $"Editor Document {i:D6}",
        1 => $"Visual Studio Code {i:D6}",
        BudgetPattern => $"Project budget {i:D6}.xlsx",
        ReportPattern => $"Annual report final revision {i:D6}.pdf",
        AccentedPattern => $"Éditeur de documents {i:D6}",
        CjkPattern => $"資料 計画 {i:D6}.txt",
        ImagePattern => $"IMG_{i:D6}_20261230.jpg",
        _ => $"development-package_module-{i:D6}_release.notes",
    } : $"Editor Document {i:D6}";
    var target = representative ? $@"C:\Programs\Entry{i:D6}.lnk" : $@"C:\Programs\Editor{i:D6}.lnk";
    apps[i] = new(title, target, SearchResultKind.Application);
}

var options = new SearchIndexOptions { AdditionalApplications = apps, FileRoots = [], ApplicationRoots = [] };

var retainedBefore = GC.GetTotalMemory(true);

var before = GC.GetAllocatedBytesForCurrentThread();

var start = Stopwatch.GetTimestamp();

var index = SearchIndex.Build(options);

var build = Stopwatch.GetElapsedTime(start);

var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

var retained = GC.GetTotalMemory(true) - retainedBefore;

var architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;

var dynamicCode = System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported;

output.WriteLine($"Process {architecture}, processors {Environment.ProcessorCount}, dynamic code {dynamicCode}");

output.WriteLine($"Corpus {(representative ? "diverse synthetic names" : "uniform historical names")}, entries {index.Count}, build {build.TotalMilliseconds:F2} ms, allocated {allocated:N0} bytes");

output.WriteLine($"Retained index delta {retained:N0} bytes; input inventory kept alive, full collections outside timed regions.");

string[] terms = ["Editor", "13942", "Missing", "ed1", "Editor Document 152718"];

var times = new double[Passes];

var hits = 0;

for (var i = 0; i < Warmups; i++)
{
    hits += index.Search(terms[i % terms.Length]).Count;
}

before = GC.GetAllocatedBytesForCurrentThread();

for (var i = 0; i < Passes; i++)
{
    start = Stopwatch.GetTimestamp();
    hits += index.Search(terms[i % terms.Length]).Count;
    times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}

allocated = GC.GetAllocatedBytesForCurrentThread() - before;

Array.Sort(times);

output.WriteLine($"Queries {Passes}, p50 {times[Median]:F2} ms, p95 {times[P95]:F2} ms, allocated {allocated / Passes} B/query, checksum {hits}");

if (representative)
{
    string[] cases = ["Editor", "document", "13942", "Missing", "vsc", "ÉDITEUR", "資料", "Editor Document 152720", string.Empty];
    foreach (var term in cases)
    {
        for (var i = 0; i < Warmups; i++)
        {
            hits += index.Search(term).Count;
        }

        before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Passes; i++)
        {
            start = Stopwatch.GetTimestamp();
            hits += index.Search(term).Count;
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Array.Sort(times);
        output.WriteLine($"Term '{term}': p50 {times[Median]:F2} ms, p95 {times[P95]:F2} ms, allocated {allocated / Passes} B/query");
    }

    output.WriteLine($"Diverse-query checksum {hits}. Synthetic name inventory; filesystem I/O is outside the timed query loop.");
}

// Account for a replaced snapshot that is still referenced by an in-flight query.
using var process = Process.GetCurrentProcess();

var firstPeak = process.PeakWorkingSet64;

var beforeReplacement = GC.GetTotalMemory(true);

before = GC.GetAllocatedBytesForCurrentThread();

start = Stopwatch.GetTimestamp();

var replacement = SearchIndex.Build(options);

var elapsed = Stopwatch.GetElapsedTime(start);

allocated = GC.GetAllocatedBytesForCurrentThread() - before;

var overlap = GC.GetTotalMemory(true) - beforeReplacement;

process.Refresh();

output.WriteLine($"Replacement {replacement.Count} entries, build {elapsed.TotalMilliseconds:F2} ms, allocated {allocated:N0} bytes, additional live {overlap:N0} bytes.");

output.WriteLine($"Process peak working set before {firstPeak:N0} bytes, after {process.PeakWorkingSet64:N0} bytes.");

GC.KeepAlive(index);

GC.KeepAlive(replacement);

GC.KeepAlive(options);

// Isolate the package merge from Shell enumeration and disk reads.
const string Prefix = @"shell:AppsFolder\";

SearchResult[] installed = [];

using var monitor = new SearchIndexMonitor(
    new() { AdditionalApplications = apps, ApplicationRoots = [], FileRoots = [], InstalledApplications = _ => installed, MaxFiles = EntryCount + 1 },
    static () => { });

var previous = monitor.Refresh(default);

installed = [new("Editor Package", $"{Prefix}Editor!App", SearchResultKind.Application)];

before = GC.GetAllocatedBytesForCurrentThread();

start = Stopwatch.GetTimestamp();

var added = monitor.RefreshApplications(Prefix, default);

elapsed = Stopwatch.GetElapsedTime(start);

allocated = GC.GetAllocatedBytesForCurrentThread() - before;

output.WriteLine($"Package added {added.Count} entries, merge {elapsed.TotalMilliseconds:F2} ms, allocated {allocated:N0} bytes.");

before = GC.GetAllocatedBytesForCurrentThread();

start = Stopwatch.GetTimestamp();

var unchanged = monitor.RefreshApplications(Prefix, default);

elapsed = Stopwatch.GetElapsedTime(start);

allocated = GC.GetAllocatedBytesForCurrentThread() - before;

output.WriteLine($"Package unchanged {unchanged.Count} entries, compare {elapsed.TotalMilliseconds:F2} ms, allocated {allocated:N0} bytes.");

if (previous.Count != EntryCount || added.Count != EntryCount + 1 || !ReferenceEquals(added, unchanged))
{
    throw new InvalidOperationException("Package refresh produced an inconsistent snapshot.");
}
