# Native AOT package decision and verification plan

[Design](../DESIGN.md) · [Project defaults](../Directory.Build.props) · [Central versions](../Directory.Packages.props)

The measurements and archived logs below came from development builds before the application rename. The commands use the current executable names. See [verification results](Verification.md) for the tested VeyloraRx build and its binary sizes.

## Drive search and folder views

The published [file probe](../tools/ProfileFiles.cs) ran on Windows x64 with dynamic code disabled. It created 180,000 synthetic filenames in 44 packed pages of up to 4,096 entries. Each page shared 16 directory prefixes. It also created a temporary folder of 1,000 real files. The probe checked the result counts, database round trip, ordering and buffer ownership, then removed its test data.

```text
dotnet publish tools/ProfileFiles.cs -c Release -r win-x64 -o artifacts/files-perf
artifacts\files-perf\ProfileFiles.exe
```

The original FilesFinal.log run used 100 warm iterations for each filename query and filter, 30 for each directory sort and 12 for cache reopening. Times are milliseconds. Allocation counts are managed bytes per pass. Cache timings span asynchronous work and use process-wide allocation counters. Other timings use the calling thread. Returned strings and filter arrays count toward allocations.

| Operation | Median, ms | p95, ms | Bytes |
| --- | ---: | ---: | ---: |
| Full filename near the end, 1 hit | 2.553 | 3.796 | 256 |
| Prefix at the beginning, 50 hits | 0.002 | 0.003 | 12,800 |
| Absent filename | &lt;0.001 | &lt;0.001 | 0 |
| Directory-only term | &lt;0.001 | &lt;0.001 | 0 |
| Warm database reopen | 17.416 | 20.081 | 21,107,418 |
| Read and validate packed pages | 17.379 | 18.993 | 384,488 |
| Read and sort by name | 0.661 | 0.931 | 145,928 |
| Read and sort by date | 0.637 | 0.791 | 145,928 |
| Read and sort by size | 0.700 | 1.019 | 145,928 |
| Read and sort by type | 0.788 | 1.163 | 145,928 |
| Filter 500 matches | 0.038 | 0.072 | 2,024 |
| Filter with no match | 0.032 | 0.037 | 0 |

The packed buffers totalled 8,422,736 bytes, about 47 bytes per entry. The observed managed retention delta was 8,607,480 bytes with page filters. A single full write took 27.206 ms and allocated 33,045,320 managed bytes. Checkpoint and disposal took another 30.803 ms. The Base64-encoded ReactiveDB 0.1.0-alpha.1 file occupied 11,230,727 bytes. These figures include the VeyloraRx codec and the database implementation.

### Duplicate and stale matches

A later Native AOT run used the same corpus. The first 50 matches were already in a reused set. The next 50 results took 0.014 ms at the median and 0.015 ms at p95. Returning their strings allocated 12,800 bytes per query, the same as the first 50 unfiltered hits. A unique match that had already been returned took 1.738 ms at the median and allocated zero bytes. These measurements cover packed matching and duplicate rejection. They exclude watcher delivery, local ranking and UI paint.

The evidence archive includes FilesFiltered.log, FilesFilteredRepeat.log, FilesFilteredThird.log and FilesFilteredFour.log. Three runs with 16 visible processors measured median warm database reopen times of 15.456 to 16.595 ms. Each run averaged 35.26 to 36.64 MB of process-wide allocations per open, above the earlier 21.11 MB. A run under load with four visible processors measured 83.553 ms and 28.15 MB. System load and buffer reuse were uncontrolled. These samples do not identify the source of the variation. All four runs verified the persisted bytes and ordering.

### What changed

- Validating each distinct directory range once per page reduced validation allocations from 40,331,720 to 384,488 bytes. In the first two runs the median fell from 56.254 to 15.167 ms. A 4 KiB bitmap per large page rejects impossible ASCII substrings before the exact scan. Short or Unicode queries still use the full comparison.
- Sharing immutable index buffers reduced full-write allocations from 41,471,736 to 33,045,472 bytes in the next run. The general byte-array API still takes a defensive copy. The final reader consumes JSON tokens directly and rejects invalid versions, page values and row shapes.
- The archive retains FilesBefore.log, FilesAfter.log, FilesShared.log, FilesSharedRepeat.log and FilesFinal.log. Timing varied substantially. One repeat before the streaming reader took 34.292 ms at the median for the near-end match and 243.600 ms for a warm database open. Even synthetic path creation and packing took over two seconds on that repeat. These samples cannot isolate a database regression.

The query probe measures packed-page matching with a reusable result list and a 50-hit limit. The desktop uses 2,048-entry pages, merges live and local results and offers up to 60 hits. The probe excludes drive discovery, cold storage, client transport, rendering, shell icon requests and startup. The folder measurement includes metadata enumeration and sorting. Neither probe bounds end-to-end latency or peak memory on a large, busy or remote volume.

### Opening independent Explorer windows

The [window probe](../tools/ProfileExplorer.cs) sent a status request to a dedicated, already running Native AOT `VeyloraRx --safe` session and then requested three windows 750 ms apart. Each sample measures the time from sending the local IPC request to receiving the reply. It includes creating the frame and controls and scheduling the initial read. It excludes shell startup and does not measure when file enumeration, icon loading or first paint finishes.

| Local sample | Window 1, ms | Window 2, ms | Window 3, ms |
| --- | ---: | ---: | ---: |
| Earlier build during other work | 209.953 | 220.201 | 184.239 |
| Earlier build, repeat | 103.451 | 105.629 | 109.299 |
| Reuse control positions and skip redundant layout | 77.645 | 99.549 | 100.576 |
| Build with dynamic sync locations | 62.867 | 64.241 | 89.023 |

These are small, load-sensitive samples. They do not establish end-to-end performance relative to Windows File Explorer. The evidence archive includes `ExplorerRequests.csv`, `ExplorerRequestsRepeat.csv`, `ExplorerOptimised.csv` and `ExplorerDynamic.csv`.

To repeat, publish the probe and run it with the dedicated safe-mode session open. Choose an unused CSV filename. The probe leaves the three windows open for inspection.

```text
dotnet publish tools/ProfileExplorer.cs -c Release -r win-x64 -o artifacts/profile-explorer
artifacts\profile-explorer\ProfileExplorer.exe --open-three artifacts\logs\ExplorerSample.csv
```

### Single-file operations

The published [transfer probe](../tools/ProfileTransfers.cs) compared the VeyloraRx file operations with silent `SHFileOperationW` calls on one local volume. After three warmups it alternated the order of the two implementations over 30 samples per case. It verified every destination byte and the expected source lifetime, with setup and cleanup outside the timed call. The raw log is `Transfers.log` in the evidence archive.

```text
dotnet publish tools/ProfileTransfers.cs -c Release -r win-x64 -o artifacts/transfers
artifacts\transfers\ProfileTransfers.exe
```

| Operation | File size | VeyloraRx median / p95, ms | Windows Shell API median / p95, ms |
| --- | ---: | ---: | ---: |
| Copy | 4 KiB | 0.530 / 0.990 | 27.827 / 69.019 |
| Move | 4 KiB | 0.222 / 0.306 | 34.228 / 40.770 |
| Rename | 4 KiB | 0.230 / 0.484 | 32.319 / 46.901 |
| Copy | 4 MiB | 2.716 / 6.130 | 31.753 / 110.722 |
| Move | 4 MiB | 0.264 / 0.401 | 32.740 / 45.406 |
| Rename | 4 MiB | 0.303 / 0.410 | 28.293 / 34.024 |

VeyloraRx allocated 384 managed bytes per copy, 360 per move and 536 per rename on the calling thread. The shell API calls allocated about 400 managed bytes. These warm API timings exclude native allocations, durability, application startup, user interaction, conflict handling and UI latency. Windows File Explorer may use other APIs. These results do not establish a speed advantage over the Windows File Explorer application.

## Published search probe

[ProfileSearch.cs](../tools/ProfileSearch.cs) builds 200,000 synthetic names, warms the search loop ten times and measures 100 queries in a published win-x64 Native AOT process. The representative corpus adds mixed scripts, accents, initials, common words and sparse hits. Full collections for retained-memory measurements occur outside timed regions with the input inventory kept live.

```text
dotnet publish tools/ProfileSearch.cs -c Release -r win-x64 -o artifacts/profile
artifacts\profile\ProfileSearch.exe
artifacts\profile\ProfileSearch.exe --representative
```

| Measurement | Earlier index | Prior reference run |
| --- | ---: | ---: |
| Uniform names, query p95 | 14.27 ms | 4.79 ms |
| Uniform names, bytes per query | 1,065 | 798 |
| Uniform names, additional retained memory | 9.60 MB | 6.40 MB |
| Diverse names, additional retained memory | 10.00 MB | 9.81 MB |

The prior diverse run measured 6.80 ms aggregate p95. The slowest individual term, `document`, measured 12.25 ms p95. The uniform index took about 182 ms to build and the diverse index took 307 ms. The extra preprocessing pays for ordered early termination and low-cost candidate rejection. The worker keeps one pending request. While ranking, it checks for a superseding request every 256 entries and checks the generation again before applying results.

The 31 December 2026 win-x64 Native AOT probe produced the following results. Each row measures 100 timed ranking requests after warm-up.

| Synthetic corpus | Index build | Query p50 | Query p95 | Managed bytes per query | Retained index delta |
| --- | ---: | ---: | ---: | ---: | ---: |
| Uniform | 147.16 ms | 0.77 ms | 3.91 ms | 798 | 6,406,632 B |
| Diverse | 309.32 ms | 0.88 ms | 6.50 ms | 940 | 9,807,944 B |

### Two live generations

The same executable holds the first index until a replacement has been built over the same inventory. A full collection before and after the second build measures additional live bytes. Process peak working set covers the entire run, including the synthetic inventory, runtime and transient sort buffers.

| Corpus | Second build | Managed allocation | Additional live bytes | Peak working set before | Peak after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Uniform | 154.62 ms | 24,721,624 | 6,399,424 | 74,579,968 B | 83,853,312 B |
| Diverse | 310.04 ms | 28,121,624 | 9,799,400 | 81,195,008 B | 93,822,976 B |

### Package refresh

The probe adds a single synthetic package to 200,000 existing entries, then sends an unchanged inventory. The changed case creates a new ordered array while a reader holds the previous one. The unchanged case verifies reference equality. Each row is one observation. The provider returns a prebuilt array, so these measurements isolate index maintenance from Windows enumeration.

| Corpus | Add one package | Allocated | Unchanged | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Uniform | 9.47 ms | 6,400,664 B | 3.80 ms | 576 B |
| Diverse | 15.97 ms | 6,400,664 B | 7.71 ms | 576 B |

The probe uses synthetic inputs and keeps the inventory alive. These timings exclude application discovery, file I/O, icon loading and the interactive cancellation callback. The retained index deltas omit the source inventory, transient refresh memory and Windows resources. Live package discovery and concurrent filesystem changes still need separate profiling. A separate Release TUnit test measured zero managed allocations for 1,024 warmed projections of the Windows access catalogue together with history updates and both chart writers. The measured loop excludes native painting and formatting the performance panel.

These are local development measurements. Concurrent build activity pushed some runs above 16 ms. File-system traversal, UI latency and the total cost of a running shell need separate measurements.

## Published desktop sample

[ProfileDesktop.cs](../tools/ProfileDesktop.cs) reads process and GUI counters from a selected VeyloraRx process. To repeat the sample, start the published desktop with `--safe`, open a search, let the results settle, then supply the desktop process ID from Task Manager.

```text
dotnet publish tools/ProfileDesktop.cs -c Release -r win-x64 -o artifacts/desktop-profile
artifacts\desktop-profile\ProfileDesktop.exe <pid>
```

### Files open in safe mode

In the 31 December 2026 Files build, the published x64 shell opened the branding directory through `VeyloraRxCtl files`. After a 2.5-second settling interval, the sampler took 16 readings over 15.21 seconds with no further input. Private memory held at 35,823,616 bytes. Working set ranged from 70,991,872 to 71,254,016 bytes. Process handles stayed at 409 and GDI objects at 126. USER objects decreased from 84 to 83. The coarse process CPU counter recorded no change. The coverage archive includes `FilesDesktop.csv`. This interval excludes connected-drive search, active transfers and the recovery guard.

The first published build with the file tools and database integration grew from 4,417,536 to 14,259,200 bytes. See [verification](Verification.md) for the latest executable sizes. This is the change across complete builds. It does not isolate any one dependency or predict working set. That client was 2,169,344 bytes. Both publish directories passed the zero-DLL check.

### Earlier search sample

In the earlier 31 December 2026 run, the published x64 desktop ran alongside Explorer with one 1,920-pixel-wide VeyloraRx bar and dock. After checking the Explorer destinations, the launcher showed results for `snipping`. Sampling began 2.5 seconds after the query. The separate sampler collected 16 observations over 15.29 seconds without input.

| Counter | First sample | Last sample |
| --- | ---: | ---: |
| Process CPU time since sampling began | 0.00 ms | 0.00 ms |
| Private bytes | 36,028,416 | 36,028,416 |
| Working set in bytes | 79,826,944 | 79,818,752 |
| Process handles | 536 | 535 |
| GDI objects | 132 | 132 |
| USER objects | 82 | 81 |

Private memory held at 36,028,416 bytes and the working set ranged from 79,818,752 to 79,831,040 bytes. Windows recorded no change in the coarse CPU counter over this interval. An earlier build sampled during development gained 176,128 private bytes and three GDI objects over 15.24 seconds. Both samples are included in the coverage archive. Neither interval establishes sustained idle cost or resource retention. This sample omits the guard, GPU counters and allocation tracing. The ten-minute idle, sustained churn and retention checks remain open. See [recovery timings](Recovery-qualification.md#native-aot-process-probe) for the separate process probe.

## Live preview measurements

The [Native AOT probe](../tools/ProfilePreviews.cs) creates three hidden windows in its own process. Each cycle registers a landscape thumbnail, repeats the same selection, changes the destination rectangle, switches to portrait and unregisters. The repeated selection checks the size while skipping an unchanged property update. The probe never enumerates other applications.

```text
dotnet publish tools/ProfilePreviews.cs -c Release -r win-x64 -o artifacts/preview-profile
artifacts\preview-profile\ProfilePreviews.exe
```

Windows x64, build 26300, 31 December 2026. The first row follows 32 warmup cycles. Time and managed bytes refer to each subsequent batch of 256 cycles. Counters are sampled after each batch.

| Total cycles | Batch ms | Managed bytes | Private bytes | Handles | GDI | USER |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 0.00 | 0 | 4,583,424 | 152 | 0 | 5 |
| 256 | 1893.96 | 0 | 4,583,424 | 153 | 0 | 5 |
| 512 | 1924.32 | 0 | 4,591,616 | 153 | 0 | 5 |
| 768 | 1931.71 | 0 | 4,595,712 | 153 | 0 | 5 |
| 1,024 | 1904.67 | 0 | 4,591,616 | 153 | 0 | 5 |

All 4,096 calls to `Show` succeeded. The measured loops allocated no managed bytes on the calling thread. Private commit varied and the handle count rose by one after warmup. These figures include calls to Windows on a development machine. They do not measure visible frame latency, GPU memory or allocations in the compositor.

## What the probes establish

Three temporary console programs were published and executed locally with .NET SDK **11.0.100**, target `net11.0-windows`, `Release`, `win-x64`, `PublishAot=true`, invariant globalization, AOT analysis and warnings as errors. Each build reached native code generation. Sizes are raw publish file lengths in bytes, excluding the separate PDB. These are small packaging experiments. They provide no estimate of shell memory, latency or final binary size.

| Inputs and reachable operations | EXE bytes | Additional DLLs | Shippable bytes without symbols | Observed execution |
|---|---:|---:|---:|---|
| ReactiveUI.Primitives + .Async 11.2.0, `BehaviorSignal<int>` and console output | 1,273,856 | 0 | 1,273,856 | Emitted 0 then 1 |
| Same plus CP.ReactiveUI.Primitives.Windows 3.0.0 and `ThemeMonitor.GetSnapshot().IsHighContrast` | 1,432,064 | 6 | 9,830,552 | Emitted 0, 1 and a Boolean |
| **Selected route** with copied VeyloraRx build props, central versions and editor configuration, only ReactiveUI.Primitives 11.2.0 directly referenced by the project, `StateSignal<int>` plus source-generated User32 call | **1,259,520** | **0** | **1,259,520** | Exited 0 after the observer received a positive monitor count |

The two comparison projects used explicit package versions in an isolated directory. They reference Async but do not exercise an async operator. The selected-route project also inherited the four configured analyzers. Initial analyzer failures were corrected in source, including the native class boundary and DLL search path. No warnings were suppressed. The temporary directory had no Git metadata, so the conditional MinVer reference stayed inactive.

The full Windows package worked for the theme snapshot. Its published output also contained `D3DCompiler_47_cor3.dll`, `ijwhost.dll`, `PenImc_cor3.dll`, `PresentationNative_cor3.dll`, `vcruntime140_cor3.dll` and `wpfgfx_cor3.dll`, together **8,398,488 bytes**. The [3.0.0 package](https://www.nuget.org/packages/CP.ReactiveUI.Primitives.Windows/3.0.0) and its [Core dependency](https://www.nuget.org/packages/CP.ReactiveUI.Primitives.Windows.Core/3.0.0) both declare a `Microsoft.WindowsDesktop.App` framework reference in their .NET 11 Windows group. The observed file list does not establish that each library was loaded. Changing the package boundary is preferable to deleting publish outputs. Keep the central version unchanged.

The initial isolated probe’s runtime package graph resolved `ReactiveUI.Primitives`, `ReactiveUI.Primitives.Core` and `ReactiveUI.Disposables` at 11.2.0. The last two are transitive. Tooling also resolved the .NET linker, native compiler, RID compiler pack and analyzers. DLL-free distribution means **zero separately redistributed DLLs**. The OS supplies libraries including User32, and the executable contains Native AOT runtime support and a garbage collector.

## Reproducing the selected route

In an isolated folder copy the two props files and `.editorconfig`. Use this project and two files with LF endings and the configured copyright header. The product is now implemented under `src/`; this isolated probe remains historical package evidence and does not qualify the complete application.

The probe project targets `net11.0-windows`, sets `OutputType` to `Exe` and `PublishAot` to `true`, and references the centrally pinned `ReactiveUI.Primitives` package. Use `dotnet new console --name VeyloraRx.Probe --framework net11.0` to create a separate project and apply those project properties before publishing.

`Program.cs` uses a single subscription to observe the result. Its captured local is a setup allocation. The program measures no event-loop allocations.

```csharp
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace VeyloraRx.Probe;

/// <summary>Reads a Windows metric and publishes the snapshot.</summary>
internal static class Program
{
    /// <summary>Publishes the initial and current monitor count.</summary>
    /// <returns>Zero when the snapshot was delivered.</returns>
    private static int Main()
    {
        const int MonitorCount = 80;
        using var state = new StateSignal<int>(0);
        var observed = 0;
        using var subscription = state.Changed.Subscribe(count => observed = count);
        state.Value = NativeMethods.GetSystemMetrics(MonitorCount);
        return observed > 0 ? 0 : 1;
    }
}
```

`NativeMethods.cs` imports [GetSystemMetrics](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getsystemmetrics) for `SM_CMONITORS`. Real layout will need monitor rectangles, work areas and DPI.

```csharp
using System.Runtime.InteropServices;

namespace VeyloraRx.Probe;

/// <summary>Provides Windows system metrics.</summary>
internal static partial class NativeMethods
{
    /// <summary>Reads a system metric.</summary>
    /// <param name="index">The metric index.</param>
    /// <returns>The current value.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetSystemMetrics(int index);
}
```

```csharp
using System.Diagnostics;

var publish = Path.GetFullPath("probe-publish");
using var compiler = Process.Start(new ProcessStartInfo("dotnet")
{
    UseShellExecute = false,
    ArgumentList = { "publish", "VeyloraRx.Probe.csproj", "-c", "Release", "-r", "win-x64", "-o", publish }
}) ?? throw new InvalidOperationException("Could not start dotnet.");
compiler.WaitForExit();
if (compiler.ExitCode != 0)
{
    throw new InvalidOperationException("Probe publish failed.");
}

foreach (var file in Directory.EnumerateFiles(publish, "*", SearchOption.AllDirectories))
{
    Console.WriteLine($"{Path.GetFileName(file)} {new FileInfo(file).Length}");
}

using var probe = Process.Start(new ProcessStartInfo(Path.Combine(publish, "VeyloraRx.Probe.exe"))
{
    UseShellExecute = false
}) ?? throw new InvalidOperationException("Could not start probe.");
probe.WaitForExit();
Console.WriteLine($"Exit: {probe.ExitCode}");
```

Use a fresh output directory for comparisons. Keep architecture, compiler version, symbols, optimization and reachable code constant when attributing a size difference. VeyloraRx now has native HWNDs and GDI owner drawing; repeat packaging measurements against the full current shell and client. Repeating just the metric probe cannot validate COM, Windows Runtime, accessibility, clipboard, signing, recovery or deployment on a clean PC.

## Performance acceptance plan

The numbers below are **provisional engineering targets**, chosen to identify regressions early. Revise them against reproducible prototype data and record the rationale. Use measurements from published VeyloraRx binaries as the baseline.

| Metric | Initial target | Measurement boundary |
|---|---|---|
| Ready to use | Warm launch p95 ≤ 250 ms, cold p95 ≤ 750 ms | Process start to first painted and keyboard-ready dock, working Reveal and guard handshake. Track index readiness independently. |
| Panel response | Warm p95 ≤ 50 ms, first or after prolonged idle p95 ≤ 100 ms | User action to first usable frame, including queueing. Record animation completion separately. |
| Active drawing | p95 CPU work ≤ 4 ms per changed frame at 120 Hz, ≤ 8 ms at 60 Hz | Layout, paint and submit. Also count missed presentation deadlines at actual refresh rate. |
| Input and layout | 0 steady-state managed bytes per event in the isolated hook decision, hit test, unchanged-state path and reusable animation step | Warm buffers first, then 100,000 operations. Include a separate end-to-end trace with observer dispatch, invalidation and native resource counts. |
| Idle | No animation ticks or paints in an unchanged scene, ≤ 0.5% of one CPU core and ≤ 1 KiB/s managed allocations on average | Ten minutes settled with default features, no user input. Label clock changes, IPC, OS events and recovery checks. Repeat display-off and with every widget enabled. |
| Resident cost | Combined UI and guard private commit ≤ 64 MiB after settling at 1080p, plus ≤ 32 MiB incremental retained index cost for the 200,000-name fixture | Measure private bytes, private working set, managed heap, native and GPU allocations separately. Record rebuild peak, old snapshot overlap, large panels and 4K separately. |
| Search | p95 ≤ 16 ms local ranking over 200,000 names, p95 ≤ 50 ms keystroke to first local results | Mixed scripts, empty, exact, ambiguous and no-match queries. No per-candidate managed allocation in the scoring loop. Report index build, refresh and OS query separately. |
| Recovery | Reveal p95 ≤ 500 ms on a responsive system, native controls usable within 5 s of a UI termination with a healthy Explorer and guard | Measure restored key handling, taskbar, tray and work area, not process exit alone. Measure hang timeout separately. |
| Retention | No monotonic resource growth across 1,000 panel open/close cycles and 100 topology or theme changes | Compare stable plateaus after warm-up and idle eviction. Confirm every transient thumbnail, COM reference, watcher and subscription is accounted for. |

### Measurement procedure

1. Record CPU, RAM, GPU, Windows build, SDK, RID, commit, power mode, resolution, refresh rate, DPI, enabled providers and index fixture. Baseline on one fixed x64 machine with a single 1080p display, 100% scale, AC power, 50 task windows and the same 200,000-name corpus. Repeat on a mixed-DPI dual display, a battery-powered system and low-memory equipment.
2. Use BenchmarkDotNet 0.15.8 outside the product for microbenchmarks of reducers, ranking, queue drain, layout, dirty rectangles and signal fan-out. Include an empty harness. Run the same workloads in a published AOT harness. Keep JIT and Native AOT results separate. Report p50/p95/p99, allocations/op, GC collections and native resource high-water marks.
3. For local hot loops bracket a fixed batch with `GC.GetAllocatedBytesForCurrentThread` on one thread. Cross-thread work needs process-wide allocation deltas and Windows performance traces. Do not format logs inside the region. Measure CPU seconds divided by wall seconds for one-core utilization. Track page faults and recovery after memory pressure.
4. Collect at least 30 launches for each launch scenario and 200 interactions per panel per configuration. Separate cold boot, warm restart and a ten-minute idle return. Include a burst scenario with file changes, rapid typing, volume drag and window churn together. Record slow samples and repeat noisy runs with the reason documented.
5. Keep raw timings and a machine-readable summary per commit. Compare medians and tails against the same rig. Investigate a repeatable regression above 10%, any missed absolute budget, newly observed hot-path allocation or unbounded growth. Fix the cause or review the trade-off before changing a target. Keep correctness, accessible controls and recovery in every performance build.
