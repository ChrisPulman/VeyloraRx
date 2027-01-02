# Native AOT package decision and verification plan

[Design](../DESIGN.md) · [Project defaults](../Directory.Build.props) · [Central versions](../Directory.Packages.props)

The measurements and archived logs below came from development builds before the application rename. The commands use the current executable names. See [verification results](Verification.md) for the tested VeyloraRx build and its binary sizes.

## Shared event delivery

Publish [ProfileSignals](../tools/ProfileSignals.cs) with `dotnet publish tools/ProfileSignals.cs -c Release -r win-x64 -o artifacts/signals` and run `artifacts\signals\ProfileSignals.exe`. These local x64 medians cover three runs with 10,000 warmups and one million broadcasts per case. Each listener updates a counter. Both approaches allocated zero managed bytes per warmed broadcast on the calling thread.

| Listeners | Dictionary traversal | ReactiveUI.Primitives signal |
| ---: | ---: | ---: |
| 1 | 5.19 ns | 2.29 ns |
| 2 | 9.34 ns | 8.10 ns |
| 8 | 34.00 ns | 15.25 ns |

The same tool added and disposed a pair of subscriptions 100,000 times, with eight existing listeners on one signal and none on the other. Direct ownership took 162.85 ns and 176 bytes per pair, a new list took 147.28 ns and 264 bytes, and a disposable set took 188.88 ns and 216 bytes. Fixed fields keep the lifetime explicit and minimize allocation for a known subscription count.

The measurements isolate synchronous dispatch and subscription management. They exclude OS event creation, scheduling, I/O, painting and startup. Timing varies with machine load and listener work.

## Short and Unicode filename search

The [grouped filename probe](#grouped-filename-search) below now includes more short queries. On Windows x64, the same extended Native AOT probe ran against `6bd0bf8` and the new index using local ReactiveDB snapshot `940f6e062`. Each value is the median of three alternating run medians, with 21 timed samples after two warm-ups. Every query checked the first 24 results against an independent ordered scan.

| Operation | Before (µs) | After (µs) | After (bytes allocated) |
| --- | ---: | ---: | ---: |
| Load 196,608 names | 33,498.5 | 36,381.7 | 1,540,289 |
| `q` | 25,745.2 | 1.0 | 0 |
| `zz` | 24,927.5 | 4.5 | 0 |
| `z9` | 24,679.9 | 5.4 | 0 |
| `é` | 25,519.8 | 0.8 | 0 |
| `pr` | 12.7 | 12.9 | 2,752 |
| `.txt` | 22.6 | 22.8 | 2,632 |
| `006588` | 252.9 | 246.0 | 104 |

The new masks added 37,632 allocated bytes across 96 pages and increased median load time by 8.6%. The persisted page format is unchanged. The synthetic filenames are ASCII, so the Unicode measurements represent a best-case miss. Common characters, collisions and groups containing many Unicode filenames can still require scanning. These measurements cover in-memory lookup, excluding drive enumeration, database reads and UI work.

## Grouped filename search

[ProfileDriveGroups.cs](../tools/ProfileDriveGroups.cs) builds 196,608 synthetic filenames in memory, spread over 96 pages of 2,048 names. It checks the first 24 results in order against an independent ordinal case-insensitive substring scan. It reads no user files. The load stage validates packed buffers already in memory. Database retrieval, text content matching, live watchers and UI latency are outside this measurement.

```text
dotnet publish tools/ProfileDriveGroups.cs -c Release -r win-x64 -o artifacts/profile-groups
artifacts\profile-groups\ProfileDriveGroups.exe
```

Windows x64 Native AOT comparison against commit `808a5c5` with the same probe and local ReactiveDB source snapshot `940f6e062`. The table shows the median of three alternating run medians, each with two warm-ups and 21 timed iterations. Durations are in microseconds. Allocation figures include returned paths and use the calling thread.

| Query or operation | Before (µs) | Grouped (µs) | Grouped bytes |
| --- | ---: | ---: | ---: |
| Load all pages | 38,509.8 | 35,684.5 | 1,502,657 |
| `xyz` | 1.0 | 1.0 | 0 |
| `006588` | 23,691.3 | 259.9 | 104 |
| `123456` | 23,297.5 | 1,584.0 | 112 |
| `018888` | 24,353.1 | 1,868.2 | 112 |
| `invoice-05` | 4,952.6 | 3,277.3 | 2,736 |
| `ffdda` | 22,528.2 | 9,985.8 | 0 |
| `pr` | 12.8 | 12.9 | 2,752 |
| `.txt` | 22.7 | 22.8 | 2,632 |
| `é` | 26,374.5 | 25,943.3 | 0 |

The extra group masks cost 393,216 managed bytes across the 96 full pages, increasing load allocations from 1,109,441 bytes. This is two additional bytes per indexed filename in this corpus, separate from the packed page budget. No bytes were added to the persisted format. The largest improvements came from numeric queries. This earlier version scanned short and non-ASCII queries linearly. Small timing differences are within ordinary run variability.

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

### Repair scan comparison

The Windows x64 Native AOT probe `ProfileFiles.exe --repair-pages` creates and retains a unique synthetic database, closes it and reopens it. It compares 180,000 names in 44 packed pages against an independently materialized inventory. Both paths use the same open ReactiveDB instance. Each run uses two warmups and 12 measured passes.

| Comparison | Median ms, first / repeat | p95 ms, first / repeat | Allocated bytes per pass |
| --- | ---: | ---: | ---: |
| Load and validate each previous search page, then compare | 25.819 / 22.575 | 35.134 / 25.048 | 382,968 |
| Compare the complete stored row directly | 1.409 / 0.877 | 2.341 / 1.060 | 624 |

The baseline measures the previous page decoding and byte comparison work without retaining an extra list. The direct comparison uses the unchanged-generation path in `ReplacePagesAsync`. Both exclude enumeration, fresh packing, database open and deserialization, changed-row writes, checkpoint, query and UI work. The allocation counter measures the calling thread. The probe rejects a comparison that resumes on a different thread. This fixture uses 4,096 names per page. The desktop scanner uses 2,048.

### Warm drive page reuse

The [Native AOT file probe](../tools/ProfileFiles.cs) ran with `--warm-pages` on Windows x64 build 26300. It prepares 180,000 synthetic names in 88 validated pages with up to 2,048 paths per page and 16 directory prefixes. Each row measures 30 passes after two warmups. The one-rename case changes the last path in the final partial page on every pass relative to the original snapshot. The probe checks the number of reused page instances. The following repeat ran after the solution build, tests and publish finished.

| Packing step | Reused pages | Median ms | p95 ms | Managed bytes per pass |
| --- | ---: | ---: | ---: | ---: |
| Repack all paths | 0 | 83.940 | 99.267 | 10,344,990 |
| Compare unchanged paths | 88 | 3.903 | 5.586 | 0 |
| One rename | 87 | 5.062 | 7.076 | 105,632 |

The earlier run overlapped a build and recorded medians of 96.232, 3.657 and 4.484 ms respectively. Both runs excluded enumeration, cache I/O, initial validation, publication, search and rendering. Changes in enumeration order can force many pages to rebuild. These numbers describe packing alone. The [later storage benchmark](Files.md#incremental-drive-commits) measures atomic commits of the drive header and changed pages.

```text
dotnet publish tools/ProfileFiles.cs -c Release -r win-x64 -o artifacts/warm-pages
artifacts\warm-pages\ProfileFiles.exe --warm-pages
```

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

## Folder read staging

The Windows x64 Native AOT [folder read probe](../tools/ProfileFolderRead.cs) enumerates one directory without opening files or printing names. It sorts by name, includes hidden entries and checks the row count and truncation state on each pass. Run from the repository root.

```cmd
dotnet publish tools/ProfileFolderRead.cs -c Release -r win-x64 -o artifacts/folder-read
artifacts\folder-read\ProfileFolderRead.exe
```

Pass an existing directory as the sole argument to change the workload. The default is the Windows system directory. The 100,000-entry limit in this sample returned 4,957 entries without truncation. Each process runs the limits in increasing order. Each limit has one initial read, three warmups and 31 timed reads. Initial allocation includes any first use of pools and static data at that point. These are filesystem-cache-warm scans, not first-paint or cold-storage measurements.

The baseline used the growing list at `ebdff73`. A five-run buffer comparison produced full-directory medians of 2,089, 1,974 and 2,329 µs with 16, 32 and 64 KiB buffers respectively. A separate comparison alternated launch order over ten processes per build using the selected 32 KiB setting. Limits through 32 entries keep the runtime default buffer. Times are medians of the per-process median and 95th percentile. Bytes are managed allocations on the reading thread per warm pass.

| Entries | Baseline bytes | Paged bytes | Median µs before → after | P95 µs before → after |
| ---: | ---: | ---: | ---: | ---: |
| 16 | 2,344 | 1,776 | 28.65 → 28.35 | 40.95 → 34.95 |
| 256 | 32,400 | 24,152 | 125.00 → 90.45 | 165.75 → 132.85 |
| 1,024 | 148,184 | 90,736 | 546.80 → 423.35 | 714.80 → 554.35 |
| 4,096 | 613,736 | 359,632 | 2,363.05 → 1,767.35 | 3,804.90 → 2,167.85 |
| 4,957 | 959,392 | 443,120 | 2,806.10 → 2,163.80 | 3,752.30 → 3,619.65 |

The median process peak working set through the final read changed from 25,219,072 to 23,783,424 bytes. Private bytes varied with GC timing. At 4,096 entries they rose from 16,521,216 to 17,391,616 and at 4,957 they fell from 17,238,016 to 13,985,792. These counters cover the whole process, including prior limits. The shared pool can retain cleared pages. Sustained concurrent reads and retention at the full entry limit still need measurement.

Staging starts with up to 256 requested rows and then requests pages of at most 1,024 rows. A row measured 32 bytes on x64. Only the exact result array belongs to the snapshot. The reader returns cleared scratch pages before sorting, including on failure or cancellation during enumeration. [TUnit cases](../tests/VeyloraRx.Shelf.Tests/FolderBufferTests.cs) cover empty and exact boundaries, omission, truncation, independent results, interrupted enumeration and a retry after cancellation on a third page boundary.

## Filtered folder rows

Run the published Windows x64 `ProfileFiles.exe --folder-order` to compare the array and compact APIs on a read-only snapshot. Each measurement used 10 warmups and 100 timed queries against 4,950 entries. The probe checked every projected index against the array result outside the timed section. Both runs overlapped other build or test work.

| Query and order | Matches | Array bytes/query | Compact bytes/query | Compact median ms, first / repeat | Compact p95 ms, first / repeat |
| --- | ---: | ---: | ---: | ---: | ---: |
| `.dll` ascending | 3,642 | 14,592 | 7,312 | 0.299 / 0.303 | 0.423 / 0.547 |
| `.dll` descending | 3,642 | 14,592 | 7,312 | 0.307 / 0.318 | 0.521 / 0.568 |
| `kernel32.dll` | 1 | — | 0 | 0.151 / 0.209 | 0.267 / 0.284 |
| Empty query | 4,950 | — | 0 | <0.001 | <0.001 |

The broad filter saved 7,280 managed bytes per query in both runs. Array medians ranged from 0.300 to 0.343 ms. Timing variation prevents a reliable speed claim. The allocation counter covers the calling thread with a warm scratch pool. Enumeration, sorting, UI delivery, rendering and drive search are outside this measurement. That implementation used full-width indexes for scattered results spanning more than 65,535 positions.

### Wide folder filters

The [projection probe](../tools/ProfileFolderMatches/Program.cs) links the production mapping source and uses synthetic sorted logical indexes. Publish with `dotnet publish tools/ProfileFolderMatches -c Release -r win-x64 -o artifacts/filter-probe`, then run `artifacts\filter-probe\ProfileFolderMatches.exe`. To measure the baseline, build the same probe against the mapping from `6d07291` in a separate checkout.

In two Windows x64 Native AOT comparisons with reversed run order, 33,333 matches at stride three across a 100,000-row input gave these results. Each process used 20 warmups and 201 timed passes.

| Mapping | Managed bytes per build | Median build µs | Median sequential scan µs |
| --- | ---: | ---: | ---: |
| Original 32-bit indexes | 133,360 | 39.2 / 38.2 | 35.4 / 35.8 |
| Split 16-bit offsets | 66,696 | 26.4 / 24.6 | 31.2 / 31.1 |

The narrow 10,000-match case stayed at 20,024 bytes and the contiguous 100,000-match case at zero. The probe checks the sum of all projected indexes and samples reverse lookups outside the timed scan. These measurements isolate the mapping. Folder enumeration, pooled scratch space, filename matching, painting and drive search have separate costs. The [wide projection tests](../tests/VeyloraRx.Shelf.Tests/WideFolderMatchTests.cs) check each forward and reverse mapping with a nonzero start and exercise gaps at the split.

## Folder sort direction

The Windows x64 Native AOT probe read 4,950 entries from the Windows system directory once per run. It measured 100 batches of 32 direction switches on the Name column after 10 warmup batches. The previous implementation cloned all entries and physically reversed the two groups. The updated implementation creates one opposite view on first use and reuses the pair. These measurements exclude that first allocation, directory enumeration, filtering, painting and switching columns.

| Run | Previous allocation per batch | Updated allocation per batch | Previous median per switch | Updated median per switch |
| --- | ---: | ---: | ---: | ---: |
| First | 5,071,104 B | 0 B | 27.08 µs | 3.12 ns |
| Repeat during build | 5,071,104 B | 0 B | 60.64 µs | 9.38 ns |

The nanosecond figures divide the batch time by 32 and are close to the clock resolution. The allocation difference is the more reliable comparison. In the first run, filtering the updated snapshot for `.dll` matched 3,642 rows in both directions, took 0.241 and 0.242 ms at the median and allocated 14,592 B for each index array. The prior medians were 0.245 and 0.242 ms with the same allocations.

Publish `tools/ProfileFiles.cs` for win-x64 and run `ProfileFiles.exe --folder-order` to repeat the read-only test on the installed system directory. Counts depend on the machine.

## Selection lookup after a folder update

The same Windows x64 Native AOT `ProfileFiles.exe --folder-order` probe compares a sequential scan with `FolderSnapshot.FindVisibleRow`. It sampled 32 evenly spaced targets among 3,642 visible entries matching `.dll` in the same 4,950-entry directory. Each run used 10 warmup batches and 100 measured batches per method and order. Every lookup checked the returned row. Both methods allocated zero managed bytes on the probe thread across the 3,200 measured lookups per case.

| Sort and run | Scan median (µs) | Lookup median (µs) | Scan p95 (µs) | Lookup p95 (µs) |
| --- | ---: | ---: | ---: | ---: |
| Name ascending, first | 6.231 | 0.091 | 7.609 | 0.094 |
| Name ascending, repeat | 9.934 | 0.209 | 12.319 | 0.212 |
| Type descending, first | 10.978 | 0.428 | 12.800 | 0.428 |
| Type descending, repeat | 11.100 | 0.428 | 12.909 | 0.431 |

These percentiles describe batch averages per lookup. They measure in-memory identity matching, excluding enumeration, sorting, filtering, list control updates and paint. The sample contains surviving entries only. TUnit also checks absent entries, case changes and file versus directory mismatches.

## Worker notifications

The shell posts one message when worker results first arrive and runs up to 16 callbacks on the UI thread. If work remains after a batch, the next message runs another batch. A failed post leaves the work queued. The next producer or message pump iteration retries the notification. This includes deferred shutdown after command delivery.

The [Native AOT probe](../tools/ProfileInbox.cs) compares the earlier one-post-per-callback loop with the production inbox. Both post to the probe thread's own Windows queue. The measurements include enqueue, posting, retrieval and execution of a reused counting callback. They exclude painting, worker contention, process startup and application callback allocations. TUnit separately checks concurrent producers, retry, reentrant enqueue and exception handling.

Run `dotnet publish tools/ProfileInbox.cs -c Release -r win-x64 -o artifacts/inbox-probe` followed by `artifacts\inbox-probe\ProfileInbox.exe`. Each case warms up 10 times before 101 measured bursts. The table shows the second run on Windows 10.0.26300.10253. All cases measured zero managed bytes on the probe thread across the measured bursts.

| Callbacks | Posting strategy | Messages | Median µs | p95 µs | p99 µs |
| ---: | --- | ---: | ---: | ---: | ---: |
| 1 | Per callback | 1 | 2.70 | 2.80 | 2.90 |
| 1 | Batched | 1 | 2.70 | 2.80 | 2.80 |
| 16 | Per callback | 16 | 30.30 | 31.40 | 48.60 |
| 16 | Batched | 1 | 3.10 | 3.20 | 3.20 |
| 1,024 | Per callback | 1,024 | 2,122.00 | 3,293.00 | 3,382.00 |
| 1,024 | Batched | 64 | 151.10 | 227.90 | 503.90 |

The first run recorded 2,260.70 µs and 157.70 µs medians for the same 1,024-callback comparison. These timings describe a single-threaded burst on this machine.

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
