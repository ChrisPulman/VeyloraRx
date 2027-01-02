# Windows x64 preview verification

## Isolated Windows verification

The [pull request workflow](../.github/workflows/verify.yml) runs `dotnet run tools\Verify.cs` on a GitHub-hosted Windows runner. The verifier builds Release, runs all TUnit suites, checks the production source inventory and combined line and branch coverage, then publishes the two Native AOT executables and rejects DLLs. A timeout fails the step. The workflow retains available Cobertura reports for seven days, including partial reports when a suite fails. A partial report cannot establish full coverage.

Use an isolated Windows runner for the full gate and live thumbnail probes. During one workstation session, a native failure test waited in `DwmQueryThumbnailSourceSize` and a hidden-window probe waited in `DwmRegisterThumbnail`. File Explorer and Search also waited on Desktop Window Manager. The cause of the compositor stall is unknown. A private Win32 desktop in the same session still shares the compositor.

## Preview recovery

The UI thread owns a hidden, disabled popup attached to the panel. A single [worker](../src/VeyloraRx/PreviewWorker.cs) serializes native registration, sizing, updates and release. It keeps only the latest pending request and at most one queued UI notification. Changing the selection, closing the panel or losing session access conceals the popup immediately. The UI checks the selected item, its process and thread identity, session availability and virtual desktop again before showing the fitted image. Animation moves the popup with the panel.

The owner never waits for a thumbnail call during teardown. A blocked native operation can still hold a worker until Windows returns. These changes cannot recover a stalled system compositor. The earlier visible preview and latency measurements below predate this presentation path. Qualify cross-thread registration, live rendering and mixed DPI on a disposable interactive Windows installation.

The [worker tests](../tests/VeyloraRx.Tests/PreviewWorkerTests.cs) simulated blocked native operations, supersession, disposal and delayed delivery. A Release run measured zero managed bytes on the requesting thread across 4,096 replacements while one request was blocked. This excludes setup, actual native calls and painting. [Panel tests](../tests/VeyloraRx.Tests/WindowCardTests.cs) use private windows and substitute both frame attributes and thumbnail presentation. [Layout tests](../tests/VeyloraRx.Layout.Tests/WindowPreviewTests.cs) exercise popup-local coordinates and simulated failures.

## Long icon scans and watcher updates

Release run `fc14fc7b649b4473b3d9ef38dbffc204` on the changes based on `a3a92da` passed all 1,787 TUnit tests in 16 suites with zero skips. Combined coverage reached 100% of lines and branches across 309 production files without exclusions.

The [earlier 320-key scan](#ordinary-icon-scans-and-native-scrolling) exhausted the 128 eviction hints. The revised cache uses 16 groups of 128 short fingerprints and 16 write positions. This adds 3,600 bytes of array data per shared cache. A capacity miss checks 256 bytes of hints in its group. Only the full identity dictionary can return an image. Clearing the cache or refreshing a folder clears the history.

The Release `LongIconScans` test waits for a fake worker to complete each miss. One pass requests each distinct path once. The peer case interleaves a request from an eight-icon working set before each scrolling request. Peer hits are excluded from these figures.

| Scrolling paths | Original hits per warm pass | Revised hits per warm pass | Revised loads per warm pass |
| ---: | ---: | ---: | ---: |
| 320 | 0 | 111 | 209 |
| 512 | 0 | 111 | 401 |
| 1,024 | 0 | 111 | 913 |

The original measurement included the peer at 320 and 512 paths. The revised run covered all three counts with and without the peer. Each revised case yielded 111 hits on each of four warm passes. The test requires at least 96 per warm pass, every warmed peer request to hit, at most 128 live handles and exactly one release per load. Hash distribution and reuse distance affect results. The policy cannot guarantee a hit for every workload.

### Scrolling during folder changes

The two-window test also runs with a file appended to each fixture folder every 80 inputs. It drains the host queue during scrolling and waits for both lists to show the final counts. Before restoring the viewport, folder refresh pulled the list away from the expected scroll position. The test now checks absolute position before and after each command. A second private desktop test inserts an item ahead of row 30 and checks that the first visible file moves to row 31.

| Release run | No additions, p95 (ms) | 12 additions per folder, p95 (ms) | Paints with additions | Elapsed with additions (ms) |
| --- | ---: | ---: | ---: | ---: |
| 1 | 3.576 | 3.072 | 1,664 | 3,171.7 |
| 2 | 3.182 | 3.856 | 1,673 | 3,370.4 |
| 3 | 3.525 | 4.186 | 1,653 | 3,421.3 |

Each case sent 960 alternating line scrolls. The 95th percentile covers native scroll dispatch through immediate list painting. Elapsed time includes file writes and host queue processing during the loop. These short samples ran alongside other verification work. They do not measure physical input, compositor latency or a speedup over Windows Explorer.

## Windows Settings handoffs and Explorer view shortcuts

Release run `bb6bf25d2d7d47678ab776865fbdc06e` based on `a7cccb8` passed 1,778 TUnit tests across 16 suites with no skips. Combined coverage reached 100% of lines and branches for 309 production files without exclusions. Both Windows x64 Native AOT output directories contained zero DLLs.

The published client listed `settings-page` in help. Missing IDs, `ms-settings:taskbar`, `display extra` and `Taskbar` each returned `invalid_usage` with exit code 2. The host test used a recording adapter for all catalogue entries. It verifies routing independently of page availability on any particular Windows installation.

The private desktop test inspected the native Details pane menu check mark after Alt+Shift+P, a held key, protected combinations and a second press from Search. A warmed loop of 10,000 view and Settings lookups allocated zero managed bytes on its thread. This measurement excludes initialisation, UI rendering, IPC and Windows activation. Physical keyboard layouts and live Settings launches remain separate qualification work.

## Appbar removal and reentrant recovery

Release run `0d629c9ea7004fb7962f870fb966f894` on the changes based on `25363b2` passed all 1,774 TUnit tests across 16 suites with no skips. All 309 production files reached 100% combined line and branch coverage without exclusions. The desktop project covered 7,455 lines and 5,125 branches.

Four [recovery cases](Recovery-qualification.md#automated-coverage) use isolated windows and simulated taskbar ownership. During shutdown each of four throwing removal callbacks sends a layout message. The checks require four original registrations, four reported errors and no remaining claims. Real desktop crash qualification remains open.

## Extended icon scans

Search the Windows verification log for `Explorer icons`. Each case records the initial pass and four warm passes. The scrolling view requests 320 to 8,192 distinct paths. A second view either stays idle or requests one of eight frequently used icons between each pair of scrolling requests. The TUnit test uses a synthetic loader and waits for each miss. It checks that at least 96 scrolling requests hit per warm pass, every warmed peer request hits, at most 128 owned icons remain live and every loaded handle is released exactly once.

The current cache replaces the original 2,048 short fingerprints with two rotating 2 KiB bit arrays. Every eviction marks two positions derived from the identity hash. After 8,192 evictions the next generation reuses the older array. A possible match only influences which entry to evict. The full identity still determines which artwork can be displayed. A false positive can change hit rates.

When a browser closes or refreshes, reusable entries lose their paths, window references, shortcut targets and disposed handles. Their storage stays within the existing 128-entry limit. The worker keeps exclusive ownership of any lookup already in progress until it discards the detached result. The reopen test holds one worker request and repeatedly queues and retires the other 127 slots for 16 cycles. Its allocation check covers only warmed UI queue and retirement work.

## Explorer window retention

Path-specific artwork can occupy up to 128 entries during a scan. Closing the last file view releases entries used exclusively by file browsers and detaches outstanding lookups. A late result is destroyed by the worker. The next browser session can reload individual previews. Stock folder and shared type icons remain available, as do icons requested by another surface such as the dock.

For comparison, the [initial isolated run](https://github.com/ChrisPulman/VeyloraRx/actions/runs/53269934841) recorded 453 GDI objects, 180 USER objects and 443 process handles after each of the last five closes. These counts include the desktop and shared system resources. Compare the same stages across runs, allowing for variation in the runner.

The compact browser and each independent window keep only the newest unpublished folder projection. The worker produces complete views in order. The UI still validates the revision before displaying one. Closing the browser detaches the callback and releases pending data even when the UI queue has yet to drain. A burst test requires one queued callback and zero managed allocations for 8,192 replacements after warmup.

After the full desktop coverage run, the verifier reruns `ExplorerWindowRetention` alone in a fresh TUnit process. Search the job log for `Explorer isolated`. Six cycles share one desktop and its icon cache. Each cycle opens two lists, sends 320 scroll inputs, adds a file per folder, waits for both lists to update and closes both windows. The test checks the window registry and native list handles after disposal. It drains callbacks before and after a 100 ms settling interval.

Compare the successive closed samples for private bytes, process handles and GDI and USER objects. These observations include the runtime and test framework. The interval does not guarantee completion of all background work. The test neither forces collection nor infers long-term retention from a short run.

## Explorer scroll measurements

Search the Windows verification job log for `Explorer scroll`. Four cases compare shared text icons and distinct file keys, each with stable folders and with files added to both folders. Each case sends 1,920 alternating line scrolls across two private desktop lists over six round trips. The tests check every position and require observed paints. The verifier reads a separate report for each case from the current run.

`p95_ms` measures native scroll dispatch through synchronous painting. `ui_bytes` totals managed allocations on the UI thread during those same intervals. The elapsed time also includes icon notifications, fixture writes and queue processing. Process private bytes and handle deltas compare the start of scrolling with the point after both lists catch up. Other tests in the same process can affect these deltas. Use them to investigate trends across runs. They cannot establish a leak or measure compositor presentation time.

The separate row cache test alternates 1,024 pairs of compact and detailed requests. It requires zero managed bytes after warmup and checks that both views reuse the path while compact rows omit details.

## Ordinary icon scans and native scrolling

Release verification `fbf68749efdf498cbb9c87d392828d3a` on `d41edfc` passed all 1,770 TUnit tests in 16 suites. No tests were skipped. Combined line and branch coverage reached 100% across 309 production files without exclusions.

The [original pressure probe](#thumbnail-lookup-and-icon-pressure) and this follow-up used the same ordinary demand calls on every pass. Each cold pass requested distinct 48-pixel targets in order. A fake loader completed each miss before the next request. The table records loads on the four following passes. The [completion-only path](#bounded-icon-redraws) was not used.

| Distinct keys | Pass 1 | Pass 2 | Pass 3 | Pass 4 |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 0 | 0 | 0 | 0 |
| 129 | 4 | 2 | 2 | 2 |
| 144 | 33 | 18 | 17 | 17 |
| 160 | 49 | 49 | 34 | 33 |
| 192 | 81 | 81 | 81 | 81 |
| 256 | 145 | 145 | 145 | 145 |
| 320 | 320 | 320 | 320 | 320 |

At 129 keys the four warm passes required 10 loads, down from 516. At 320 keys the scan outlasted the bounded eviction history. There is no general hit-rate guarantee. The TUnit scan checks handle accounting and at least 75% warm hits for the 129- and 144-key cases. With a deliberately stalled worker, eight additional 129-key scans reused pending storage with zero managed bytes allocated on the requesting thread. The displaced in-flight result was released separately and the worker processed the remaining 128 requests newest first.

### Two-window measurements

Run the following command on Windows from the repository root.

```cmd
dotnet run -c Release --project tests\VeyloraRx.Tests -- --treenode-filter /*/*/*/RepeatedNativeIconScrolling --output Detailed --show-test-results all --show-stdout All
```

Each run used an isolated desktop, two real native lists and 120 new text files per folder. Three round trips of 80 lines per direction per list produced 960 alternating line-scroll commands. A test observer counted WM_PAINT messages across the two lists. The loop serviced up to one coalesced icon notification before each input. Elapsed time includes that work. The 95th percentile measures only dispatch of WM_VSCROLL through the immediate UpdateWindow call.

| Release run | List paints | Elapsed (ms) | 95th percentile (ms) |
| --- | ---: | ---: | ---: |
| 1 | 1,691 | 2,838.5 | 2.952 |
| 2 | 1,689 | 3,009.3 | 2.900 |
| 3 | 1,691 | 2,801.3 | 2.797 |

Every input moved the requested list by one row. These short local samples exclude physical device input and compositor presentation. They do not establish a comparison with Windows Explorer or performance during sustained external changes.

## Bounded icon redraws

Release run `ce2ff1594ca04fd3bc98cad35aec763d` on `10e060a` passed all 1,766 TUnit tests in 16 suites with no skips. Combined line and branch coverage reached 100% across 309 production files without exclusions. The 16 warm cache-only passes allocated zero managed bytes on the calling thread.

The [original pressure probe](#thumbnail-lookup-and-icon-pressure) used demand lookups on every pass. The follow-up used the same sequence of 48-pixel identities with one ordinary demand pass and four worker-completion passes. Each initial lookup finished before the next key. At capacity the completion passes read the cache without changing recency.

| Keys | Initial requests | New requests per completion pass | Fallback symbols per completion pass |
| --- | ---: | ---: | ---: |
| 128 | 128 | 0 | 0 |
| 129 | 129 | 0 | 1 |

The 129th key still requires one eviction. The four completion passes together avoid 516 extra loads in this synthetic sequence. Repeating the entire sequence as ordinary demand can still cycle the cache.

The TUnit pressure test reads 129 entries for 16 warm passes and checks calling-thread allocations, worker counts, eviction order and releases. It also requests the displaced item again through ordinary demand. A separate private desktop test opens two Explorer windows and exercises native launcher painting with 129 targets. It sends four completion messages and checks that a pending navigation paint still schedules discovery. These tests use a controlled icon loader. They do not measure real shell extraction or sustained input latency.

## Thumbnail lookup and icon pressure

Release run `eacf36d02c2f4435ab5b270524d70c4e` on `978218f` passed 1,763 TUnit tests across 16 suites with no skips. Combined coverage reached 100% of lines and branches across 309 production files without exclusions.

The 17 additional suffixes passed size, casing, locality and cloud recall checks. The tests observed zero managed bytes on the calling thread during 1,024 warmed eligibility passes over all added suffixes and during 32 local path validations at both one and twelve child directories. These figures exclude pool warm-up, COM, icon creation and drawing. Native empty PDF and CR3 fixtures exercised cache misses and type fallback. Real provider artwork depends on the Windows thumbnail cache.

A separate synthetic probe visited distinct 48-pixel keys in fixed order five times, waiting for a fake loader to complete each miss before proceeding. With 128 keys the first pass missed 128 times and the next four missed zero times. With 129 keys every pass missed 129 times. This establishes an eviction problem in the shared icon cache under sequential scans. Actual asynchronous repaint frequency across several Explorer windows still needs measurement.

## Desktop theme layouts and motion

Run `d987f5d986dd4096bb87a2459fb951fc` included the shortcut changes from `db57832` in the desktop and Windows suites. All 1,752 TUnit tests in 16 suites passed with no skips. The combined verifier reported 100% line and branch coverage across 309 production files without exclusions. Both win-x64 Native AOT publish directories contained zero DLLs. The combined Release build finished with zero warnings and errors.

Private desktop tests checked the taskbar button positions after switching families and alignment, displaced appbar grants, timer failure, delayed frames and return to the resting bounds. The trajectory calculation allocated zero managed bytes across 1,024 warmed samples per family. The [light and dark previews](Appearance.md) were rendered offscreen using the production gallery and button painters. These checks do not establish frame rates or visual parity with other operating systems.

## Windows shortcut creation

Release run `6cc5fab658ef412088cc6047dca565ad` on base `d6985f1` used ReactiveDB 0.1.0-alpha.2. All 1,746 TUnit tests in 16 suites passed without skips. The combined verifier confirmed 100% line and branch coverage across 307 production files without exclusions.

Both the compact and standalone file menus created shell links for a file and a folder on isolated desktops. The tests checked the persisted header, preservation of the target and unchanged shortcut bytes on a second attempt. A separate Windows test read back the executable target without invoking it and exercised pre-cancellation, a missing source and a rejected shell status. These tests do not simulate power loss during shell serialization.

## Explorer wheel input and media previews

Release run `aab4c161fa8a49299513db936df20740` with ReactiveDB 0.1.0-alpha.2 passed all 1,737 TUnit tests in 16 suites without skips. Combined line and branch coverage reached 100% across 306 production files without exclusions. The shell and client win-x64 Native AOT distributions contained zero DLLs.

Two isolated Explorer windows exercised Ctrl+wheel wrapping, partial deltas, selection retention and modifier handling. Tests exercised video extension and file attribute checks, allocation-free version lookup over 1,024 warmed reads, queued preview invalidation during a blocked load and notification delivery to a closed window. The video fixture checks metadata only. Actual thumbnail availability depends on the Windows cache.

## Recovery storage and file shortcuts

Release run `7962017d69e047efb6b5f20d69d6c118` resolved ReactiveDB 0.1.0-alpha.2. All 1,732 TUnit tests passed in 16 suites without skips. The verifier reported 100% line and branch coverage across 306 production files without exclusions.

Recovery tests distinguish missing paths from a directory at the journal location and a file locked against reads. After the lock is released, recovery replays the original intent. Fresh staging uses a unique name and exclusive creation so a prior interrupted file remains untouched. Reading the cached host identity and session 1,024 times after warmup allocated zero managed bytes on the test thread. Explorer identity is still verified on each match. The [separate process probe](Recovery-qualification.md#native-aot-process-probe) passed 38 cases.

The compact file list and Explorer resolve Ctrl+A, Ctrl+I, Ctrl+C, Ctrl+X and Ctrl+V from the same constants used to compile the native menu labels. The tests cover assigned and unassigned keys. Physical keyboard layouts and IME use remain to be qualified.

## Folder tab and sidebar drops

Release run `e7bcecbea0e4417f8cf52c05884a158c` on base `3235b2a` with ReactiveDB 0.1.0-alpha.2 passed 1,736 TUnit cases across 16 suites without skips. Combined line and branch coverage reached 100% across 306 production files without exclusions.

A private desktop received a native file list at the coordinates of an inactive folder tab. The copy appeared in that folder and the current tab stayed selected. A drop on an inactive This PC tab started no transfer. Layout tests mapped two synthetic sync accounts and rejected virtual targets. A separate test set the offline attribute on a temporary file and verified that the destination stayed empty. Search tests checked the live Downloads registration and an unregistered identifier. These checks do not exercise a live sync provider or change folder redirection.

## NTFS publication under interruption

Release run `05ce6ba842d046948125e306d93fcce3` used ReactiveDB 0.1.0-alpha.2. All 1,727 TUnit tests in 16 suites passed without skips. The verifier confirmed 100% line and branch coverage across 305 production files without exclusions. Both win-x64 Native AOT publishes contained zero DLLs.

The publication test created a hard link during packing, supplied a simulated journal event and checked both authorized names and the checkpoint after reopening ReactiveDB. Other tests simulated drive loss, root replacement, invalid response lengths and cancellation during the final journal read. Each validation path allocated zero managed bytes over 256 warmed checks with synthetic journal blocks. These measurements cover validation alone. Physical unplug, live journal wrap and cross-session service testing remain outstanding.

## Control Panel access

Release run `e1a81aac35054004b391eb066ed7aac2` resolved ReactiveDB 0.1.0-alpha.2. All 1,715 TUnit tests across 16 suites passed with zero skips. The verifier measured 100% line and branch coverage across 305 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

On Windows build 10.0.26300.10253 the 16 [Control Panel items](Windows-access.md#control-panel-items) matched their local CLSID registrations and canonical application names. The published client advertised the new topic. It returned `invalid_usage` and exit code 2 for a missing ID, an extra argument, a canonical name, a switch and a path. Isolated tests verified executable and argument selection, command rejection, icon routing and both file menus using injected handoffs. Opening each destination on supported editions and observing any redirects remains a live qualification task.

## Recovery, drive cancellation and Explorer commands

Release run `82197aa5dee94e8b8a1ec2f3df003822` resolved ReactiveDB 0.1.0-alpha.2. All 1,705 TUnit tests across 16 suites passed with zero skips. The verifier measured 100% line and branch coverage across 305 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

- The published recovery probe passed 38 scenarios with real processes, guard messages and journals. It simulated shell controls. The interrupted reservation tests also covered losing the guard and receiving Reveal between the final takeover check and reserving screen space.
- The published cache probe recovered the original one-page generation after interruption during journal staging. Interrupting after acknowledgement or during checkpoint recovered all 32 new pages. These were process interruptions on synthetic databases. Physical power loss remains unqualified.
- Isolated named pipes remained available after repeated synchronous and asynchronous handler exceptions and delivery callback failures. The client received a correlated `handler_failed` response without internal exception text for handler errors. Cancellation retained its existing connection behavior.
- A warmed loop of 1,024 packed page search and visitor misses with a live cancellation token allocated zero managed bytes on the calling thread. This measurement excludes indexing, result construction and UI work.
- Isolated desktop tests exercised the navigation pane, filtering and clearing search, size and attribute selection, and preserving selection while resizing the visible list.

## Explorer attribute search

Release run `0af0151acfab4140895fff124569da33` used ReactiveDB 0.1.0-alpha.2. All 1,693 TUnit tests across 16 suites passed with zero skips. The verifier measured 100% line and branch coverage across 305 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

The drive catalog test checked the same archive flag filter against a folder snapshot and indexed results after refresh. Synthetic metadata tests covered all ten flags, missing metadata, cancellation, misspellings and offline content rejection. The warmed `ext:txt size:>1 attr:archive` predicate allocated zero managed bytes on the calling thread across 1,024 matches. This measurement excludes parsing, result storage and live drive metadata queries. Live cloud provider testing remains open.

## Thumbnail refresh

Release run `7b9784d9af874bfba612675475c21424` used ReactiveDB 0.1.0-alpha.2. All 1,677 TUnit tests across 16 suites passed with zero skips. The verifier measured 100% line and branch coverage across 305 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

The new tests exercise filtered and reordered folder rows, independent timestamp and length changes, refresh of one folder and disposal of late worker results. The warmed metadata projection and icon cache hit loops each measured zero managed bytes on the calling thread over 1,024 iterations. These measurements exclude background work and cold Windows thumbnail lookups.

## Cached image thumbnails

Release run `5ed579f4ac3a4c1388205ff978e0ced3` resolved ReactiveDB 0.1.0-alpha.2. All 1,672 TUnit tests across 16 suites passed with zero skips. The repository verifier measured 100% line and branch coverage across 305 production files without exclusions. The Windows x64 Native AOT desktop and client publishes contained zero DLLs.

The Windows tests used real GDI bitmaps and checked pixel access before and after ownership transfer, independent icon copying, oversized image rejection, cache misses and file type fallback. The Windows suite alone covered the entire new thumbnail file. Other production coverage spans multiple suites.

A separate local probe requested a 48-pixel square thumbnail for `branding/icon-dark-512.png` from Windows before measuring cache hits. The production cache-only reader then returned an icon in 10 of 10 attempts in both a managed run and a win-x64 Native AOT run. This checks one warmed PNG on this machine. It does not measure cold cache latency or scrolling performance.

## Explorer extension display and drag cancellation

Release run `ce43229cdd9e40a2a01cbb81a070f6cd` used ReactiveDB 0.1.0-alpha.2. All 1,667 TUnit tests across 16 suites passed with zero skips. The verifier measured 100% line and branch coverage across 304 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

Private desktop tests checked all five layouts, independent windows, selection retention, unchanged folder request count and full clipboard paths. After warmup, 1,024 prefix length calculations for a Unicode document name allocated zero managed bytes on the calling thread. This measurement excludes painting and initialization.

An isolated drag test interrupted pending icon gestures with session lock, Windows reveal and a pending guard signal. The simulated drag handler received no files until a fresh gesture. Physical cross-application dragging and interruption after OLE takes control remain unqualified.

## Explorer view and sort menus

Release run `e9d5acf86787445d813561c04dd07efa` used ReactiveDB 0.1.0-alpha.2. All 1,664 TUnit tests across 16 suites passed with zero skips. The repository verifier measured 100% line and branch coverage across 303 production files without exclusions. The Windows x64 Native AOT desktop and client publishes contained zero DLLs.

Isolated desktop tests checked native row heights, independent windows, selected rows across sort changes, explicit sort directions and menu check marks. They also exercised failed submenu creation, cleanup after a rejected attachment and a Windows reveal that cancelled a hidden-item change before a successful retry. The tests simulated command choice using the menu tracking callback.

## Explorer folder menus

Release run `7701dcf9b56d465b9583f352a3d1f438` used ReactiveDB 0.1.0-alpha.2. All 1,657 TUnit tests passed across 16 suites with zero skips. The verifier measured 100% line and branch coverage across 302 production files without exclusions. Both Windows x64 Native AOT publishes contained zero DLLs.

Private desktop checks exercised both menus, multi-folder ordering, mixed selections, a full tab strip and asynchronous refresh with zero or one selected row. After warmup, 1,024 iterations checking eight filtered folders and one drive per iteration allocated zero managed bytes on the calling thread. This measurement covers eligibility only. Creating the popup, opening tabs and reading folders are outside the measurement.

## Explorer file locations

Release run `2b400fe6799e4902bccf8f12b3a26604` used ReactiveDB 0.1.0-alpha.2. All 1,650 TUnit tests across 16 suites passed with zero skips. The verifier reported 100% line and branch coverage across 302 production files without exclusions. Both win-x64 Native AOT outputs contained zero DLLs.

Private desktop tests verified that opening an indexed result selects the correct non-first row, preserves the search and shares its existing worker. They also checked drive roots, multi-selection, mismatched item kinds, parent navigation and a failed window initialization followed by a successful retry. These tests check recovery from a failed request. They do not measure cold startup or simulate power loss.

## Named pipe deadlines and recovery

The [listener recovery tests](../tests/VeyloraRx.Ipc.Tests/ListenerRecoveryTests.cs) hold seven real clients open on an isolated Windows pipe and inject a reset failure after the eighth client receives its reply. A replacement must serve the next client while a previously connected peer remains usable. The tests check the exact callback count, duplicate-host rejection, shutdown during repair and endpoint reuse after a replacement fails. These checks simulate the failure at the pipe operation boundary.

Each server lane owns one four-byte header across connections. The client shares one header across both directions of an exchange. TUnit checks that a partial header cannot contaminate the next reply, an empty argument list reuses storage and a throwing desktop command returns `handler_failed` without replay or loss of the next queued command. The reader validates the length before renting storage, decodes only the declared bytes and clears that range before returning the buffer. The server releases the request buffer before dispatch. TUnit checks successful parsing, malformed JSON, truncated reads and cancellation after header validation with an oversized buffer and an out-of-frame sentinel.

The packaged probe checks a 128-character correlation ID and rejects longer or blank IDs and blank topics. A 64-character unknown topic, 128 extra arguments and an 8,192-character extra argument must reach command validation and return `unsupported`. It disconnects after one length byte and after one of two declared payload bytes before exercising all eight lanes.

The packaged probe sends six malformed status requests to the safe-mode host. It checks duplicate commands, an escaped duplicate request ID, an unknown member, an object in place of the argument array, a version outside the signed 32-bit range and a second top-level JSON value. Each connection must close without a reply. A subsequent status request must succeed and the saved settings and plans must remain byte-for-byte unchanged.

The [packaged command probe](../tools/ProbeCommands.cs) bypasses CLI validation to submit 129 arguments to the safe host and checks the correlated `invalid_request` reply. It checks immediate disconnects for negative, zero and oversized lengths, then starts eight concurrent exchanges with missing payloads. Each must disconnect without data between four and ten seconds after connection for the five-second server deadline. A subsequent protocol request and a packaged CLI status query must both succeed. Settings and plan bytes must remain unchanged. This checks recovery in one Windows logon. Cross-session isolation needs separate evidence.

The integrated Release run passed 1,488 TUnit tests across 16 projects with zero skips. The verifier confirmed 100% line and branch coverage across all 281 VeyloraRx production files, including automatic properties. Raw reports include the external ReactiveDB dependency, which is only partially covered by these tests. The search and desktop tests used identical copies of local ReactiveDB revision `940f6e062`. Both win-x64 Native AOT publishes passed the zero-DLL check.

All 52 IPC tests passed in Release and as a win-x64 Native AOT executable. Mtpunittestmcp reported 381 of 381 lines and 192 of 192 branches in the managed IPC assembly.

On an isolated Windows pipe, a zero-length frame previously terminated the entire listener. After the fix, zero, negative and oversized lengths each closed one connection. A valid request succeeded immediately after each rejection. Incomplete headers and incomplete bodies expired without reaching a handler. A separate server accepted a command and withheld its response until the client canceled and disconnected.

Another test occupied all eight connections with callbacks that waited past cancellation. All eight received cancellation and their pipes closed without delivery notifications. While all eight permits were still held, a ninth request received a correlated `busy` reply. The test then released the callbacks and verified a fresh request and its delivery notification. The production timeout was five seconds and the independent test guard was twenty seconds. A handler that ignores cancellation still holds its callback permit until it returns. These tests used the current Windows session and do not qualify separate sign-ins.

## Command queue verification

The Release IPC suite passed 48 tests with zero skips. Mtpunittestmcp reported 379 of 379 lines and 190 of 190 branches for VeyloraRx.Ipc. Publishing the same test project for win-x64 with `-p:PublishAot=true` and running the native executable also passed all 48 tests. Coverage came from the managed Release run.

The desktop test build stopped with MSB3883 while copying the ReactiveDB net11.0 Release reference assembly at source revision `12691021e`. A subsequent Defender scan detected `Trojan:MSIL/FormBook.CD!MTB` in both the reference and runtime assemblies in the sibling checkout at `aa4e62c3c`. Those specific artifacts remain unverified. With protection enabled, Defender reported no threats in the net11.0 Release runtime and reference outputs built from the separate local ReactiveDB revision `940f6e062`. This does not establish a result for the NuGet package.

The queue integration run on top of `dd33cea` with the desktop drop fix passed 1,482 tests in 16 projects. This included expiration, overflow, a fresh Resume and shutdown on a private desktop. The repository verifier reported 100% line and branch coverage for all 281 application source files. The raw reports also contain ReactiveDB. A separate dispatch test confirms that expiration after a command starts cancels the caller and does not cause automatic replay.

## Previous full verification at d605561

Release verification, 31 December 2026, .NET SDK 11.0.100, win-x64.

| Check | Result |
| --- | --- |
| Build | 33 VeyloraRx projects plus local ReactiveDB, zero warnings and zero errors |
| Native AOT desktop | VeyloraRx.exe · 16,429,568 bytes · zero additional DLLs |
| Native AOT client | VeyloraRxCtl.exe · 2,200,576 bytes · zero additional DLLs |
| TUnit | 1,447 passed in 16 test projects, zero failed, zero skipped |
| VeyloraRx line coverage | 13,346 of 13,346 · 100% |
| VeyloraRx branch coverage | 8,359 of 8,359 · 100% |
| Compiler and source audit | 280 production source files · passed |
| [Native AOT recovery probe](Recovery-qualification.md#stalled-journal-writer-and-replacement-takeover) | 37 simulated faults passed twice, including [shell loss after replay](Recovery-qualification.md#transient-explorer-startup-failures), [release during unfinished recovery](Recovery-qualification.md#release-during-unfinished-recovery), [delayed taskbar visibility after guard loss](Recovery-qualification.md#delayed-taskbar-visibility-after-guard-loss), [failed waits and emergency recovery with rejected or queued notifications](Recovery-qualification.md#emergency-recovery-without-ui-acknowledgement), [delayed replay after UI stall or window loss](Recovery-qualification.md#recovery-without-a-responsive-host), [delayed taskbar recovery after owner exit](Recovery-qualification.md#delayed-taskbar-recovery-after-owner-exit), [revocation during a hide](Recovery-qualification.md#reveal-during-takeover), a stale guard during a replacement takeover, a transient Explorer launch failure, loss of either journal record after both peers exit, early shell exit and cold taskbar retry |
| Safe-mode desktop on earlier build | File Properties via keyboard and toolbar, Reveal, Resume and clean shutdown |

The [right-click menu tests](../tests/VeyloraRx.Tests/FileContextTests.cs) use native test controls and injected command choices. They check selection changes during tracking, disabled items, batch copy, name prompts, file opening and launch failure. Live shell extensions remain available through Windows Explorer.

An earlier run timed out waiting for the destination after a rename and move. Both folder views now reject [pre-transfer results](../tests/VeyloraRx.Tests/WatcherSelectionTests.cs) applied after completion. The original operation sequence passed eight consecutive repeats and the full suite with its existing timeout. The layout suite took 81.5 seconds on this run. The DWM `NativeFailures` test was still active after 60 seconds and then passed. The delay remains unexplained.

The [calendar tests](../tests/VeyloraRx.Tests/CalendarTests.cs) cover zone selection on three surfaces, edit limits, leap years, first and last calendar months, and filtering by the displayed appointment date. A [private desktop test](../tests/VeyloraRx.Tests/DesktopActionTests.cs) activates Today and an installed zone in the native list, then checks focus and the unsaved draft. Narrator and localized labels still need live checks.

The [appointment tests](../tests/VeyloraRx.Plans.Tests/PlanZoneTests.cs) cover relative dates across midnight, persistence, missing and repeated hours, unavailable zones and calendar limits. A private desktop test checks the rejection message and unchanged plan count. Live sleep and time-zone changes still need qualification.

The [Windows access tests](Windows-access.md#native-taskbar-and-quick-actions) verify 14 new shortcut sequences and their search labels. The private desktop checks verify a rejected handoff keeps the panel closed and the Resume window visible without taking focus. Physical shortcut qualification is pending.

The [alias tests](../tests/VeyloraRx.Ntfs.Tests/NtfsAliasTests.cs) exercise a denied directory listing, a filtered directory, malformed link buffers, stale IDs and a real alias rename during encoding. The simulated journal reports the concurrent link change, and the second image contains only the current visible name after a ReactiveDB reopen. A new link after two single-name checks appears on the next publication. The [paired benchmark](Files.md#optional-ntfs-indexing-service) measures the cost of repeating unchanged checks. Cross-account service access remains unqualified.

The [NTFS recovery tests](../tests/VeyloraRx.Ntfs.Tests/NtfsCatchUpTests.cs) use synthetic journal boundaries and real temporary files. They verify the number of MFT scans, the committed cursor and the filename returned after reopening ReactiveDB. They also exercise a native read reporting a lost entry, distinguish access denial and reject records that cross block boundaries. Four [Native AOT benchmark runs](Files.md#optional-ntfs-indexing-service) measured zero managed allocations on the replay thread during 10,000 same-name updates and 1,000 unchanged checks. Service installation and physical journal wrap remain untested.

The [live change probe](Files.md#filtering-live-file-changes) compared the previous collect-all loop with the new visitor over 8,192 synthetic changed paths in three Native AOT processes. The [TUnit tests](../tests/VeyloraRx.Search.Tests/DriveVisitTests.cs) check that a rename can finish on another thread while the query is processing a result and that the caller rejects the stale traversal.

The [text search probe](Files.md#text-search-costs) measured 232 managed bytes per warm candidate for both single and multiple literals. The paired Native AOT runs covered 1 KiB and 128 KiB prefixes. The desktop tests check split Unicode sequences across read-ahead windows, cancellation and long matches.

The [file menu tests](../tests/VeyloraRx.Tests/FileContextTests.cs) send Windows context messages on a private desktop. They create and release native menus and substitute a deterministic command choice for interactive tracking. They check selection, keyboard placement, navigation and closing the window during the menu loop. They also reject nested requests and stale commands after an independent recovery signal, Reveal, session lock or normal desktop shutdown. The host uses [EndMenu](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-endmenu) to end native menu tracking on the desktop thread. Physical input and visible menu rendering still need manual verification.

### Packaged command persistence

After the coverage and publishing checks, [Windows verification](../.github/workflows/verify.yml) extracts both executables from the same preview ZIP. The [command probe](../tools/ProbeCommands.cs) requires a disposable GitHub-hosted Windows profile. It refuses to run alongside an existing instance or with existing settings, plans or recovery storage. It launches the extracted host with `--safe` and invokes the extracted client with `--json`.

Before the shell starts, the probe checks that argument-free commands reject extra arguments locally. It checks the argument count and joined text limits, including separator spaces, blank input and embedded newlines. With the host running, it rejects malformed preference values and Windows destination IDs, then checks that the shell still answers status requests.

The probe sets a theme, layout and display policy, then saves a task, UTC appointment and countdown. It checks that rejected commands preserve the exact settings and plan bytes. After a clean Quit and a second safe launch it queries the three saved preferences and appends another task to confirm the host reloaded the original plan rows. Both sessions must report alongside, revealed and alongside across Reveal and Resume. Stop must close the second session. Only startup status reads are retried. The probe never requests takeover and does not qualify live shell access across sign-ins.

### Earlier published checks

The published client listed all 36 topics in help. It returned exit code 2 and `invalid_usage` for each of `performance extra`, `plans extra`, `pins extra` and `performance-x` with JSON output. Private desktop TUnit checks compare the returned and actual pages for all 23 panel routes and aliases. Filtered Search, Run and Access checks include a two-word query. On Windows build 10.0.26300.10253 the published safe host showed the expected window titles for `performance`, `plans`, `pins`, `dock`, `timer`, `todo`, `event`, `access privacy`, `search calculator` and `run calendar`. Status and diagnostics reported `alongside`. All 16 concurrently submitted status clients returned that mode with exit code zero. The final `quit` returned `handed_off` and the process exited. This checks one Windows sign-in session and leaves transport isolation across sign-ins and takeover qualification open.

On Windows 10.0.26300.10253 the published safe-mode host reported `alongside`. In the standalone file window, Ctrl+L opened the build directory and Ctrl+A selected the executable and its symbols. **Windows Explorer** opened that directory with both items highlighted. The test tab and host were closed. This check preceded the final relative-path and embedded-null validation. TUnit exercised both file surfaces with the Windows parser and a substitute for the final selection call, including mixed parents, cancellation and location fallback. Live cloud and mixed-provider behaviour remains unqualified.

The [NTFS batching benchmark](Files.md#optional-ntfs-indexing-service) runs as a separate Native AOT executable. The desktop package contains the client and shell. It does not install or run an indexing service. The coverage archive includes the benchmark source and paired results in `NtfsPaired1.log`.

The write notification recovery test passed five additional runs. It uses native write watches on temporary directories, a controlled filename watcher and two initially missing roots. A separate test injects a native overflow during backoff. Physical drive removal and network interruptions remain unqualified.

The isolated file operation test now waits for the renamed path before selecting Cut. Waiting for an unchanged row count allowed a stale row to pass. Eight consecutive focused runs passed with the original timeout. The NTFS tests use synthetic journal records and real temporary file identities. An installed indexing service and journal wrap on a live volume remain unverified.

Private desktop tests exercise [background selection updates](Files.md#selection-during-folder-updates) with two independent native lists. They check inserts between selected items, movement out of the directory, a file replaced by a same-name folder, early publication during a rename, follow-up Properties and a 1,025-item selection. The tests use isolated temporary files.

The [ZIP command](Files.md#zip-archives) was exercised through both Explorer surfaces with zero, one and two selected items. TUnit also checked invalid names, cancellation before work, timestamps, deep trees, an unreadable file, retained partials and refusal to overwrite. A separate Native AOT probe read back all 4,194,304 synthetic bytes of a Unicode-named file and verified an empty directory entry. Creation took 54.30 ms in one run. This is a functional check, not a comparative benchmark.

The [reference-table benchmark](Files.md#optional-ntfs-indexing-service) generated 250,000 MFT records in memory. The original poll allocated 48 bytes per call. Reusing the replay callback eliminated those allocations in four Native AOT runs and the TUnit check over 1,000 idle polls. Binary record fixtures covered an overlapping baseline, a directory rename with a child, full reference reuse, deletion, cancellation, incomplete moves, stale cursors, reset and invalid ancestry. One test resolved real Windows references and staged a permitted file under the test account. The live standard-user probe read 1,023 unnamed journal records and Windows denied MFT enumeration with error 5. No elevated capture or whole-volume timing is claimed.

The [Native AOT peer probe](../tools/ProbeNtfsPeer.cs) verified the server process and session on both connections to a child process, rejected a different PID and verified a real system file under impersonation. The child packed its authorized name into one page with a volume serial and journal checkpoint. The parent received the page, checked the serial, loaded it under the expected drive root and found the file using the packed search index. One run and ten repeats passed. TUnit exercised both verification outcomes, invalid handles, unavailable services, stale owner checks and a simulated service restart before writing the private request. The two processes used the same interactive account. No service was installed. A session-zero service, its process access permissions and cross-account isolation remain unqualified.

A separate catalog test used a temporary ReactiveDB cache and a substitute service transport. A complete two-page response skipped enumeration and reopened on the next refresh without another request. An absent service, serial mismatch, journal mismatch or movement, truncation, corrupt last page, budget overflow, timeout, transport cancellation and forced repair all used the local scanner. A real pipe test covered a 128 KiB transfer. In-memory tests rejected every truncated prefix of a small two-page response. These checks do not measure whole-volume indexing speed.

The peer probe also accepts `--disconnect`. The parent waits for a child builder to enter a simulated blocking operation, closes discovery and keeps the private request open. The child observes cancellation, checks reversion and exits. The parent requires a successful exit and EOF without a private response. Nine win-x64 trials took 1.86–37.66 ms from discovery closure through child exit, with a median of 2.32 ms. These timings measure cooperative cancellation of a waiting builder. They do not include a blocked volume read. [TUnit disconnect tests](../tests/VeyloraRx.Ntfs.Tests/NtfsDisconnectTests.cs) cover a six-second inventory, a cancelled desktop fetch with immediate endpoint reuse, invalid discovery traffic, EOF before acknowledgement and a truncated accepted image.

The [Native AOT session probe](../tools/ProbeNtfsSession.cs) rejected an identification-only client and verified a real file batch under an impersonation token over a private local pipe. Tests confirmed thread reversion after normal return and exceptions, cancellation, truncated requests, malformed headers and invalid drive selectors. An x64 layout test reads the native counted string and object attribute fields. The NTFS project reported 100% line coverage with no unexecuted getter entries. These checks used one account and one process. Cross-account isolation, server authentication by the desktop and installed service recovery remain open.

The Native AOT link probe counted two verified names for the system copy of kernel32.dll, matching Windows fsutil. A missing file failed identity verification. The TUnit fixture denied the test account directory listing rights on one temporary parent. Only the other alias reached staging. Both names resolved after restoring access. Tests covered mismatched volume and file IDs, invalid components, cancellation and interrupted enumeration. The batch test verified all 64 siblings, mixed stale and invalid entries, rejected a 65th candidate, cancellation and a junction to a listable directory. The ACL fixture also verified batch denial, invalidation of provisional matches and recovery after restoration. [Identity measurements](Files.md#optional-ntfs-indexing-service) cover the current user. Authenticated service impersonation and concurrent ACL changes remain unqualified.

A live watcher test with no packed candidates reached the 60-result limit from 61 newly created files. It passed three additional focused runs. The earlier full run passed the tests but missed the early return when competing notifications changed the live overlay.

The [explicit search probe](Files.md#explicit-drive-search-allocations) measured three queries across 65,536 synthetic names. TUnit checked the allocation budget and cross-separator matches on short and long paths.

In earlier runs the search suite passed twice more with two logical processors (232 cases each), as did the 24 drive-focused desktop cases. Synthetic volumes exercised a blocked first enumerator, independent progress on two later drives, cancellation and a reassigned letter immediately before persistence. Tests also checked a content hit after more than 60 rejected candidates, restoration from ReactiveDB, folder metadata, text crossing decoder buffers and separate native write notifications. The [cache measurements](Files.md#drive-cache-measurements) use synthetic names.

The [NTFS probe](Files.md#optional-ntfs-indexing-service) ran unelevated. Windows returned 1,023 journal records without names and denied direct volume access. The live data-only check declined provisional reuse. The 101 NTFS tests included a real hard-link fixture with simulated MFT records and journal checkpoints. The desktop codec found the accessible alias exactly once and omitted it when its parent was marked hidden. The builder rejected stale identities, link counts and journal positions. The tests also exercised accepted and rejected intervals with controlled buffers, including journal resets, missing records, nonprogressing cursors, unexpected reasons and the sixteen-block limit. Desktop integration tests used a real ReactiveDB cache and injected journal changes to verify early publication, reconciliation and freshly read content. They do not establish privileged throughput, security isolation or service integration. No service was installed.

Four TUnit cases cover ordinary refresh and repair with an inventory reduced to one or zero pages. All four exposed an obsolete match on the next larger warm start before the fix. The corrected runs report zero obsolete matches from the first publication. The [repair comparison](Native-AOT-evidence.md#repair-scan-comparison) measures the unchanged-record path separately.

The [compact filter probe](Native-AOT-evidence.md#filtered-folder-rows) checked 3,642 matching rows in both directions. Allocation per warm query fell from 14,592 to 7,312 bytes. TUnit also checks offset boundaries, scratch buffer reuse and invalid row indexes.

Folder tests check all column and direction transitions, bounds, filtered transfer and drop paths, compact sort reversal and the newest query arriving during a blocked first read. The [published folder probe](Native-AOT-evidence.md#folder-sort-direction) measures metadata operations separately from UI rendering.

Private desktop tests create empty text documents through both Explorer surfaces, preserve an existing file on collision and reject parent traversal. Toolbar bounds are checked at six width and DPI combinations.

Drive cache tests use a temporary root and a private desktop. They check that memory-only scans leave a saved database byte-for-byte unchanged, the preference survives reload, and repeated rebuilds share a single worker. They also check the unavailable-index notification. Physical drive removal and live network timeouts remain unqualified.

The file window and compact menu tests intercept requests for Network and Recycle Bin. Address tests cover all 20 registered Windows folders, mixed casing, unknown names and extra arguments. A layout test checks four sync accounts at 1280 × 680. These checks leave native restore operations and live network access to Windows.

## Reproduce

From a Windows development environment with the .NET SDK, Windows SDK and MSVC x64 build tools, run the following in the repository root.

```text
dotnet run tools/Verify.cs -- --coverage-only
dotnet run tools/Verify.cs -- --publish-only
```

The coverage command builds Release, runs the TUnit executables on Microsoft Testing Platform and writes per-project Cobertura XML to a fresh directory. [Coverage.config](../tools/Coverage.config) sets [SkipAutoProperties](https://github.com/microsoft/codecoverage/blob/main/docs/configuration.md) to false. No source, method, branch or class exclusions are configured. The verifier uses compiler sequence points to flag missing production documents, including generated interop. It accepts either capitalization of the branch flag. It requires a complete observation of every reported branch count at a line, since Cobertura cannot identify complementary partial branches across runs.

The first selection verification run (`1b828c33ce59444c932e32da47209d56`) timed out after ten seconds waiting for Windows to assign a virtual desktop ID in `OpensDocumentedManager`. The probe passed in isolation and in the complete rerun without changing the timeout or assertions. The cause of the delay remains unconfirmed.

For run `4c86d7144f264396a9f232215b3427c6`, the table counts unique source lines under VeyloraRx’s `src` and takes the highest covered branch count per line across all 16 Cobertura files. The raw reports retain the local ReactiveDB dependency. Mtpunittestmcp reported 18.96% lines (15,462/81,544) and 14.87% branches (9,141/61,484) across the combined reports using its own aggregation. The VeyloraRx suite does not exercise all of ReactiveDB. No coverage exclusions were added.

### ReactiveDB 0.1.0-alpha.2

Run `940c55e3903a494db68963b293184e5d` passed all 1,646 TUnit tests across 16 suites. The repository verifier measured 100% line and branch coverage across 301 VeyloraRx production files with no exclusions. The first run exposed a gap when a filter removes the focused Explorer row. `FilterRemovesUnselectedFocus` now exercises that case on a private desktop.

The package build used the central version pin with no local project override. NuGet restored [ReactiveDB 0.1.0-alpha.2](https://www.nuget.org/packages/ReactiveDB/0.1.0-alpha.2) from nuget.org. `dotnet nuget verify --all` verified its author and repository signatures. A local Microsoft Defender scan of the restored package directory reported no threats. The package's net11.0 DLL and the Release copies in the desktop, desktop tests and search tests had the same SHA-256 digest, `69eeaa33d3ff18e5a105601594366cb1216692b2f85e61002ff83af9c274a16e`.

The Windows x64 Native AOT [recovery probe](../tools/ProbeCacheRecovery.cs) recovered the original one-page generation after interruption during journal staging. It recovered all 32 new pages after acknowledgement and during checkpoint staging. All cursors matched the recovered pages. These were abrupt process exits in fresh temporary databases. Physical power loss remains untested.

The [drive commit probe](../tools/ProfileDriveCommit.cs) verified 64 pages of 2,048 entries across eight reopens. All 16 cursor-only updates survived reopening. With concurrent test activity, opening the database took 27–40 ms in the first workload and generation lookup took 13–17 µs. In the separate `--cursor` workload, updates 7 and 15 took 66.47 and 47.34 ms to commit and close, with about 5.82 MB allocated each. Other updates took 4.62–8.02 ms. The measurements were queued for the ReactiveDB orchestrator against [#828](https://github.com/ChrisPulman/ReactiveDB/issues/828).

### ReactiveDB integration

The Release tests and Native AOT publish used a source snapshot of the sibling checkout at `12691021e80a45634ced1e6978ac38ad2df90943`. See the [default format retest](Files.md#default-format-retest) for a paired comparison against `6557f656c`. Both desktop and search test copies matched the Release ReactiveDB DLL by SHA-256. The cache tests cover atomic page and checkpoint replacement, a changed journal and interrupted scans.

Defender detected `Trojan:Win32/Wacatac.B!ml` in the net11.0 DLL from NuGet 0.1.0-alpha.1. The finding remains unresolved. At the time of that earlier run, local scans of the newer source, its Release build and both Native AOT publish folders reported no threats. Those scans do not adjudicate the NuGet binary. Protection remained enabled. See the [integration follow-up](Backlog.md#reactivedb-integration-follow-up).

## Layout identity and Undo

The layout tests supply a mixture of complete and incomplete identities, invalid monitor rectangles and malformed placements. A recording adapter checks which placements reach the native boundary. The event tests inject creation and destruction for the same handle while a refresh is pending. The session tests retire one of two Undo entries and simulate a lifetime event inside placement. The launcher test uses an isolated desktop with simulated external windows.

These checks cover events delivered to the shell. Windows can queue an event until after a placement request. The hook cannot revoke a request Windows has already accepted. Same-thread handle reuse before delivery, hook installation failures and physical multi-display transitions still need live qualification.

## Drive cache refresh

The [Native AOT interruption probe](../tools/ProbeCacheRecovery.cs) launches a separate writer with a new synthetic database for each phase. The writer exits without unwinding when a file watcher observes a staging file, or immediately after the write returns. Another process checks the recovered journal cursor, the page count and every packed page. All four runs produced the following results.

| Interruption | Recovered generation | Trials |
| --- | --- | ---: |
| Journal staging | Previous single page | 4/4 |
| After commit acknowledgement | All 32 new pages | 4/4 |
| Checkpoint staging | All 32 new pages | 4/4 |

The staging trials each left a temporary file visible before reopening. File watcher delivery is asynchronous, so a future journal trial may observe a complete new generation if publication wins the race. The probe rejects mixed results. It does not simulate disk failure or physical power loss.

Catalog tests preserve the original checkpoint and journal bytes on invalid data, rebuild into one shared replacement, and restore both synthetic volumes at restart. When a writer holds the primary lease or the replacement fails, the live scan remains searchable with partial status.

The [recovery and reopen checks](Files.md#recovery-and-reopen-costs) exercised a missing page, a stale ordinal outside the declared count, a cancelled replacement and a similarly prefixed drive. Replaying a copy of the committed journal restored the replacement and its new cursor while preserving the neighboring drive. The Native AOT probe measured 28 warm reopens per converter.

The [incremental commit probe](Files.md#incremental-drive-commits) compared 28 warm updates per layout. TUnit covered legacy migration, malformed headers, missing pages, retained buffers and journal recovery before and after a shrinking update with a second drive present.

The [warm packing measurements](Native-AOT-evidence.md#warm-drive-page-reuse) cover unchanged scans and a single rename. TUnit checks exact ordinal reuse, persistence of a case-only rename between unchanged pages, and recovery of a damaged volume while another stays readable.

## Live primary recovery

All 18 Native AOT process scenarios passed in `LiveProbe1.log`. The [live primary retry](Recovery-qualification.md#live-primary-retry) confirmed that the journal survived guard timeout and host withdrawal until a replacement was visible. The process probe uses simulated Windows surfaces. The recovery test project passed 153 tests, including missing-journal retry from shared memory.

## Cold recovery

All 17 native process scenarios passed in `ColdProbe1.log`. The [cold primary retry](Recovery-qualification.md#cold-primary-retry) checked the retained journal after both peers exited and a replacement taskbar failed to appear before the deadline. The fixture simulated shell surfaces and left the active desktop alone.

## Guard process lifetime

An earlier run timed out waiting for test-owned child processes in `NativeWaitAndProcessBoundaries` and `ExecutableIdentityMismatch`. The original timeouts did not reproduce on an unchanged rerun. Their cause remains unconfirmed. The tests now wait for a child readiness line before inspecting its identity or measuring exit. They retain their original two- and five-second exit deadlines. The identity test no longer launches a timed network command.

A focused run then caught an exited child whose wait handle still appeared live. The guard now checks exit status as well as the native wait result. After that fix, all four focused cases passed in ten consecutive runs. The evidence archive retains the failing pre-fix run as `LifetimeRepeat1.log` and the ten post-fix runs as `LifetimeRepeat2.log` through `LifetimeRepeat11.log`. See [recovery qualification](Recovery-qualification.md) for the separate Native AOT measurements.

## Incoming file drops

The [drop tests](../tests/VeyloraRx.Tests/ExplorerDropTests.cs) check the actual Windows file acceptance flag on isolated browser frames. They deliver native file lists to the window procedure and wait for the shared worker and folder refresh. They verify a mixed file and folder copy, Unicode names, source preservation, conflict protection and a separate staged paste. Other cases reject busy, pending and editing destinations, drive overviews, invalid handles, malformed headers, truncated names, relative paths, volume roots and oversized batches. The tests use temporary fixtures. The row targeting test takes coordinates from the native list on an isolated desktop. It filters the folder names, reverses the sort order, switches density and scrolls with a different row selected. It verifies that the copy lands in the hovered subfolder, that a file row targets its parent and that a nonclient drop starts no transfer. A separate calculation checks row 70,001 without creating 70,000 folders. A physical pointer drag from a live Windows Explorer session remains unverified.

## File clipboard

[File clipboard tests](../tests/VeyloraRx.Clipboard.Tests/FileClipboardTests.cs) pass private movable memory to Windows DragQueryFileW to check Unicode paths, network paths and ordering. They exercise invalid and oversized selections and failed ownership transfer. [Routing tests](../tests/VeyloraRx.Tests/ClipboardPathTests.cs) intercept writes from both file views and verify that local paste survives a busy clipboard. [Import tests](../tests/VeyloraRx.Tests/ClipboardImportTests.cs) copy fixture files through both views and preserve a staged private cut. They check reader ownership, pending navigation, keyboard repeat, Windows modifiers, busy operations and an empty clipboard. The clipboard tests round-trip a private movable block through the same parser used by [drag and drop](../tests/VeyloraRx.Tests/ExplorerDropTests.cs). These checks leave the interactive clipboard untouched. Windows denied creation of a private [window station](https://learn.microsoft.com/en-us/windows/win32/winstation/window-stations). A live cross-application paste remains unverified.

A separate Windows x64 Native AOT probe used a private movable allocation with 1,024 synthetic Unicode paths including a UNC path. Windows DragQueryFileW confirmed the count. The production decoder returned all paths in order. Two runs of 100 warm reads averaged 0.067 and 0.075 ms per list, each allocating 90,136 managed bytes per list. These measurements cover decoding and comparison in memory. They exclude clipboard contention, delayed rendering by another application, disk operations and painting.

## Copy as path

The [merged Properties tests](../tests/VeyloraRx.Tests/ExplorerSelectionTests.cs) use real list controls on a private desktop, resolve shell identifiers and create a Windows data object. They substitute the final display function to check repeated requests, failure reporting and compact menu selection. A mixed file and folder batch also reached the display callback without invoking single-item Properties.

A separate Windows x64 Native AOT probe compiled the production selection and apartment sources and invoked the real Windows sheet for two new nine-byte text files. A short-lived single-threaded COM apartment returned success but Windows subsequently displayed an error. The final thread-pool implementation displayed **2 Files, 0 Folders** and **18 bytes** in one Properties dialog. The dialog was closed without applying changes. This probe verifies the handoff independently of the desktop host. Installed third-party property handlers and remote files still need qualification.

The [path clipboard tests](../tests/VeyloraRx.Tests/ClipboardPathTests.cs) use native lists on an isolated desktop and intercept clipboard writes. They check quoting and ordering, Unicode and network paths, selection and text limits, keyboard focus, auto-repeat, pending navigation, a busy clipboard and preservation of a staged file copy. A warmed formatter for 1,024 existing path strings allocated exactly as many managed bytes as one output string of equal length. The measurement excludes path capture, clipboard ownership and the native text copy.

## Choosing an app

The [Open with tests](../tests/VeyloraRx.Tests/OpenWithTests.cs) use temporary files and isolated desktop windows. They dispatch the standalone toolbar command and the compact menu, inspect the pinned UTF-16 path, owner, null class and execution flags, and simulate success, cancellation and failure. A [layout test](../tests/VeyloraRx.Tests/AbiTests.cs) verifies the optional class pointer offset and native structure size. These tests replace the Windows dialog entry point. Displaying the live picker and opening a file in a chosen application remain manual checks.

## Primary taskbar identity

The [read-only probe](../tools/ProbeTaskbarIdentity.cs) captures the primary taskbar once. It warms up with 1,024 matches, initializes the timer and then checks the same identity 1,024 more times. Any mismatch fails the run. TUnit also checks incorrect creation times, sessions, roles, process IDs, unreadable handles and unrelated executables. The live test requires Explorer's primary taskbar on the interactive desktop.

```text
dotnet publish tools/ProbeTaskbarIdentity.cs -c Release -r win-x64 -o artifacts/taskbar-identity
artifacts\taskbar-identity\ProbeTaskbarIdentity.exe
```

With the build and tests finished, three separate Native AOT processes ran the same probe in the order below. The baseline used the recovery sources saved immediately before the optimization.

| Identity lookup | Time for 1,024 matches | Managed bytes on calling thread |
| --- | ---: | ---: |
| Single native handle | 18.006 ms | 0 |
| Previous managed process lookup | 6,973.363 ms | 14,851,008 |
| Single native handle, repeat | 17.554 ms | 0 |

These results describe one primary taskbar on this machine. Capture, native allocations, full heartbeat processing, takeover and restoration are outside the measured interval. The native path opens a read-only process handle, compares UTC creation ticks, session and full image path, checks for process exit and closes the handle in a finally block. An unavailable identity still prevents mutation.

## VeyloraRx smoke test

The published desktop started with `--safe` and reported `alongside`. The client opened a separate file window. In the repository’s branding directory, **Alt+Enter** opened **hero-dark.png Properties**. After selecting the light image with the pointer, **Properties** on the toolbar opened **hero-light.png Properties**. The dialogs closed without applying changes. Reveal and Resume returned the session to `alongside`, and Quit closed the process. Private desktop tests captured the compact menu handoff and simulated shell errors. This live check covered local PNG files. Drive, cloud and third-party property pages still need qualification.

Before the taskbar lifetime update, the published `VeyloraRx.exe --safe` started alongside Explorer. The client opened the [accessibility actions](Accessibility-actions.png) and [keyboard layout list](Input-layouts.png). Searching for `Win+Ctrl+Enter` and `Ctrl+Shift+Esc` found Narrator and Task Manager respectively. The Task Manager preview displayed its application icon. These checks stopped at the preview and left the system shortcuts and input language untouched. The client reported `alongside → revealed → alongside` across Reveal and Resume. Quit closed the test session.

After warmup, 1,024 filtered Task Manager projections with shortcut lookup allocated zero managed bytes on the test thread. A separate 1,024 guard lease checks across eight simulated displays also allocated zero managed bytes on the calling thread. The [16 recovery scenarios](Recovery-qualification.md#native-aot-process-probe) used native processes and simulated taskbars. The independent guard detected a reused secondary taskbar handle without waiting for the owner to poll. TUnit also exercised failed session queries, per-monitor native errors during replay and fallback, and shell availability at the final poll. An additional process check retired both original handles and delayed the new primary taskbar until after the guard observed the replacement shell. A timeout and a secondary-only snapshot were tested separately in TUnit. The observations exclude real Explorer and hardware qualification.

On an earlier build, the published `VeyloraRx.exe --safe` opened the [launcher](Launcher.png). The published `VeyloraRxCtl status --json` reported `alongside`. The launcher displayed a [live preview](WindowPreview.png) of a dedicated chart window and opened the [Snap panel](Snap.png) without rearranging any windows. Two `VeyloraRxCtl files window` requests opened separate windows in one process. The quit command closed the session.

The remaining screenshots of the new controls use an isolated preview profile running the same desktop code. Its file picker used Windows wallpaper folders and omitted personal sync roots. The [sync status crop](SyncStatus.png) is from an earlier live provider check. The screenshots show the UI and do not serve as timing measurements.

## Earlier development evidence

The checks below predate the name change. Command names and paths have been updated for the current tree, and links now point to the corresponding current views. Run the probes again to compare builds.

- The published safe-mode desktop opened three separate **VeyloraRx File Explorer** windows in one process. Closing two left the third available for address entry, switching between tabs and selecting a file. The compact panel opened alongside it. **Window** opened that folder in another separate frame.
- An earlier native build displayed four distinct shortcuts in each of three simultaneous windows. A read-only comparison of native button text against the local account and library folder names matched all four before and after **F5**. The logs record counts only. A separate TUnit test started with no accounts, added a root, removed it through a simulated Windows settings notification and added a different location from the compact view. It checked both windows, the compact picker and navigation without modifying user registrations.
- The drive view found OneDrive Personal, a work account and two synced libraries. A read-only check of both account roots showed [live availability icons](SyncStatus.png) and the selected item's availability text. The saved crop contains only the status column. Work Folders and transfer errors were checked with controlled fixtures and decoded properties. No live enterprise Work Folders deployment or actual provider error was exercised.
- A TUnit fixture directed the compact panel and two Explorer windows at the same synthetic volume. All three reflected an external file creation. After closing one window, the others reflected removal of a test fixture file. Separate tests covered multiple volume keys in one database, reassigned serials, cancellation and cache failures.
- A blocked synthetic enumeration received a queued repair followed by a device invalidation. Only the latter cancelled the pass. One replacement scan completed. Tests changed serials during restore and warm and cold enumeration, reopened the original cache, and checked startup alongside a drive without a serial. A fault in the second watcher propagated to the startup waiter and released the first watch. These tests use isolated fixtures. Physical disconnection, network timeouts and sustained native overflow still need qualification.
- Private desktop tests opened selected folders in display order, checked independent tab histories and rejected incomplete, mixed and over-capacity selections. They exercised compact and window commands, repeated and protected keys, and cleanup on native and I/O startup errors. Toolbar bounds checks covered 420 to 2,560 device pixels at 96 and 144 DPI.
- An earlier instrumented run observed 1,352 bytes on the query thread during `LiveQueryReuse`. The overlay now keeps one span lookup for the lifetime of its dictionary. The unchanged zero-byte assertion passed in the full run and three additional instrumented runs of 1,024 iterations. The cause of the earlier allocation remains unconfirmed.
- On a private desktop, TUnit inverted a 100,000-row virtual list with rows 1, 70,000 and 70,001 selected. It verified the complementary count, a high row index, and restoration of the original selection. After warmup, two more calls to the native selection helper allocated zero managed bytes on the test thread. Up to 1,024 selected indexes use stack space. Larger partial selections reuse an integer buffer shared on the desktop thread. This measurement covers index capture and range changes. It excludes status text, deferred painting, native allocations and folder enumeration.
- Tests in both Explorer views checked filtered selection, toolbar and keyboard routes, auto-repeat, modifiers, and command focus. Compact toolbar rendering exercised full labels and narrow symbols. The native range operation uses [LB_SELITEMRANGEEX](https://learn.microsoft.com/en-us/windows/win32/controls/lb-selitemrangeex) with descending endpoints to clear each formerly selected run.
- Private desktop tests drove native extended ListBox selection, select all, clear, filtered file copy into the compact panel, mixed file and folder copying, stale selection during refresh and same-volume move retry. A conflict on the second file preserved the existing destination and left the remaining source available for a different destination. The tests use control messages and simulated modifier states. Physical mouse and keyboard gestures still need qualification.
- Compact panel tests drove extended ListBox messages on an isolated Windows desktop. They copied mixed rows through Actions into a standalone window, moved filtered files with keyboard shortcuts, checked that search editing retained Ctrl+A, and rejected a stale selection, an oversized selection and paste during navigation. Simulated key repeats did not initiate a transfer.
- Isolated folder copies preserved hidden file contents and empty subdirectories. Tests rejected a destination inside the source, a repeated paste and a tree beyond the depth limit. The compact menu copied a folder and kept the first copy intact after a collision. Offline and reparse attributes were tested directly. Live sync providers and changes to junctions during a copy were not exercised.
- A synthetic watcher received 32,768 rename and failure pairs during a blocked metadata read. One repair request arrived before the read resumed. Neither live matches nor cached page matches were returned after overflow. The test checked that no further queued file was inspected. A separate repair test seeded ReactiveDB with an old filename, queued repair alongside a refresh and checked every publication for stale paths. The following warm startup restored the new filename.
- The [Files panel](Files.png) opened in the published safe-mode shell through `VeyloraRxCtl files --json`. A temporary folder showed one file, then two with updated names after an external rename and create. No manual refresh was issued. The smoke test quit the owned shell and removed the temporary folder. A separate interactive check switched from detailed to compact rows in the branding directory.
- TUnit used temporary roots to test warm reopening, corrupt and blocked caches, file notifications, cancellation, stale views, partial inventories, actual native file operations and refusal to overwrite. A directory rename retires old descendants and scans the incoming tree. Tests cover stale and duplicate matches before an eligible file, hidden ancestors, newer events winning a race and overflow repair. A warmed loop of 1,024 live queries and a separate packed-page rejection check each measured zero managed bytes on the calling thread. No live system drive crawl was required. The tests also cover virtual list commands on an isolated desktop.
- [Native file measurements](Native-AOT-evidence.md#drive-search-and-folder-views) cover a synthetic 180,000-name inventory and a real 1,000-file temporary directory. The coverage archive includes the raw runs. No end-to-end response-time guarantee follows from the measurements.

- [Package.cs](../tools/Package.cs) checked the executable headers and verified each ZIP entry with SHA-256. A folder containing managed DLLs and a folder lacking VeyloraRx.exe were both rejected. The existing archive digest stayed the same. This check establishes file integrity within the build. Publisher authentication remains open.
- In the published shell running with `--safe`, the [live window card](WindowPreview.png) showed a disposable chart via DWM. Switching to Snap replaced the thumbnail with the zone diagram. TUnit covers inaccessible identities, unavailable desktop membership, lock, dismissal and native failures. The [native preview probe](Native-AOT-evidence.md#live-preview-measurements) measured 4,096 calls on three hidden test windows. A separate 1,024-iteration dock test grouped a resolved shortcut with a running application without managed allocations after warmup. An isolated desktop test used the pin buttons with filtered results and verified persisted order.
- A dedicated, disposable test window started at (130, 160) with a 742 × 448 rectangle on a 1,920 × 1,032 work area. Selecting **Snap → Left half** produced (0, 0), 960 × 1,032. **Undo last arrangement** restored all four original bounds. An earlier check with **Ctrl+S** and **Page Down** selected **Right third**, which produced (1,280, 0), 640 × 1,032. The [picker](Snap.png) also reached the last two zones with the wheel and page buttons. Page Up restored the first selection. This was a safe-mode test on one display.
- VeyloraRx uses [Shell change registration](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shchangenotifyregister) for AppsFolder. It [locks the notification](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shchangenotification_lock) only to check for a change and releases it before scheduling a background refresh. TUnit covers registration, cleanup, coalescing, simulated provider changes and bounded repair. Real installations and removals still need qualification. Manual refresh remains available if the Shell omits an event.

- An earlier published client and safe-mode shell exercised the 32 command topics then available at least once, plus local help and version. Settings commands used their read forms. Plan commands opened their panels without adding entries. A test notification stayed in the host's in-memory list. The coverage archive includes the command and response status log.
- The [Explorer panel](Folders.png) showed 20 destinations with the `shell:` filter. The [read-only folder probe](../tools/ProbeFolders.cs) resolved all 20 names on Windows build 26300 x64. In the earlier command run, a real `folder control-panel` request returned `handed_off`. Explorer opened **All Control Panel Items** and the verification closed that window. A raw URI and an unrelated power command were rejected. The other 19 destinations were checked through name resolution and injected launch tests.
- A second `--safe` launch and a separate `--restore` each produced `revealed`. An explicit Resume returned to `alongside`. Both `stop` and `quit` reported `handed_off` and closed the host windows. The timer and private-desktop tests covered a reveal arriving before window creation, during guard startup, during taskbar mutation and after a missed notification.
- The guard rejected changed Explorer identities, incorrect taskbar roles and invalid shared state. In the lost-journal probe the coordinator verified that the surviving guard restored only the two originally visible simulated surfaces.
- Windows icon tests exercised a native console resource, a dotted directory name, an extensionless file and a missing stock folder icon. Local directories use [SHGetStockIconInfo](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetstockiconinfo) with a local resource fallback.
- The pipe tests use isolated names. A client that rejects a server session sends zero request bytes. These checks do not establish publisher identity.
- The [published recovery probe](Recovery-qualification.md#native-aot-process-probe) originally passed eleven cases with separate owner and guard processes and simulated taskbars. The current probe covers sixteen. The [search measurements](Native-AOT-evidence.md#two-live-generations) include two live generations. [Desktop sampling](Native-AOT-evidence.md#published-desktop-sample) used a separate read-only process.

### Earlier preview checks

- The published [appearance gallery](Appearance.png) opened in safe mode. Clicking **macOS 27 Dark** moved the checkmark to the selected tile and the client returned `macOS27Dark`. The client applied and read back the other eight values. The [comparison images](Appearance.md) show all six fixed palettes on the same Windows access query. The final sequence reported `alongside → revealed → alongside` and Quit closed the test windows. Sample settings were cleared after the run.
- TUnit checked JSON round-trips and rejected invalid theme names. Private desktop tests exercised keyboard and pointer commands, filtering, narrow-screen fallback, 96 and 144 DPI painting, grouped and compact docks, active indicators, auto-hide, region cleanup and simulated work-area reservations.

- On the published safe-mode host, `access native:` returned eleven routes. Paging showed the installed [management](Administration.png) and [diagnostic icons](Diagnostics.png). No administration tool was started. The client reported `alongside`. Both `folder device-manager` and `folder invalid-route` returned `unsupported` with exit code 1. A literal Windows path returned `invalid_usage` with exit code 2. Quit returned `handed_off` and the host windows closed.
- The safe-mode [Windows access panel](Windows.png) opened from the published client. Filtering by `easeofaccess` listed the [accessibility actions](Accessibility.png). Further filters included storage recommendations, update history, device encryption, voice activation and Narrator. These checks stopped at the preview. At that point TUnit checked the icon or shortcut for each of the 146 catalogue actions and distinct symbols for the 15 accessibility settings. An earlier GDI check resolved the 98 distinct glyphs in the previous shortcut and tile tables in Segoe Fluent Icons.
- With the host running alongside Explorer, a second `--safe` invocation and an independent `--restore` each changed the reported mode to `revealed`. After each invocation, Resume returned to `alongside`. No Explorer taskbar was hidden.
- Earlier safe-mode checks in this preview exercised more of the desktop. The published [launcher](Launcher.png) opened in safe mode alongside Explorer. Selecting **Layout** opened the [workspace preview](Layouts.png). The native client reported Balanced and All, then followed the sequence `alongside → revealed → alongside`. Quit closed the shell windows.
- The Windows access panel displayed shortcut labels and the [Performance panel](Performance.png) rendered real samples. The command client opened the filtered access panel, calendar, help, clipboard, shelf, calculator search, settings and controls. Tests injected key handoffs. The interactive check stopped at the Windows Start preview to leave the user's active desktop unchanged.
- The published launcher displayed [File Explorer](Application.png) in the result list and preview. After adding AppsFolder discovery, a second search returned the installed Notepad application ahead of file matches. Selecting Calculator opened a new Windows Calculator window. The test closed that window and left Explorer running. A live dock check showed application icons and a grouped window count. The launcher showed the installed [Snipping Tool](Packaged.png) and its separate capture action with the registered icon. The check left capture inactive.
- TUnit covered package discovery, invalid identities, cancellation, a failing provider, manual removal, native icon lookup and an injected launch handoff. The integration tests require a Windows user with at least one registered packaged application that supplies an icon. Icon tests include a stalled worker, expiry, eviction, late results after a session change and native handle release.
- Storage tests locked a test file and temporarily replaced its parent directory with a file. In both cases expired timers stayed pending, the UI reported the failure and the subsequent retry succeeded. Other tests covered plan rollback and a drop onto an unreadable shelf.
- Search monitor tests covered superseded inventory scans, publication under sustained changes, a changed file under the same query, watcher startup errors, recovery after overflow and an unavailable watcher alongside a healthy root. Clipboard tests checked opt-out formats, unknown session state, lock redaction and unlock. Preference tests exercised backup fallback and local conflict choices.
- Tests created real Win32 controls and window placements on private desktops. Injected monitor snapshots covered negative origins, scaling, display removal, loss of every display, fullscreen yield and routing between workspaces. Simulated external windows checked tiling, undo and stale identity handling.
- Window closure and plan deletion tests covered explicit confirmation, expiry, cancellation and stale targets. Panel keyboard tests covered matching key releases and modified chords that must remain available to Windows.
- Recovery tests used temporary journals, real named events, mapped snapshots, process handles, private windows and a separate test hotkey. They exercised guard loss, startup failure, direct reveal requests, acknowledgement, identity rejection, replay, transient restore failure and callback failure. The simulated Explorer adapter controlled visibility without changing the signed-in user's shell.
- Warmed allocation checks measured zero managed bytes across 1,024 stable status updates and a separate 1,024 iterations of Windows catalogue projection, history insertion and chart generation on the test thread. Warm icon lookup and dock grouping each measured zero managed bytes over another 1,024 iterations. These tests measure the calling thread and exclude native resources and background discovery. The [Native AOT search probe](Native-AOT-evidence.md#published-search-probe) measures ranking separately.

### Dock monitor routing

A dock refresh reads the monitor of each task once and uses those results across displays. Up to 128 handles fit in a stack buffer. Larger snapshots borrow a buffer from the shared pool for the duration of the refresh. The shell keeps one dock projection and defers nested updates until the current pass finishes. With one dock, all tasks appear there and no monitor lookup is needed for projection.

Private desktop TUnit tests counted calls to an injected monitor resolver for 1, 128, 129 and 1,024 tasks. Two docks required exactly one lookup per task. A nested notification produced one additional complete pass. Removing the secondary display reduced projection lookups to zero. A separate test moved a fullscreen popup from the primary display to a negative-origin secondary display and then reported unknown ownership. Only the owning header yielded, and both headers returned when ownership became unknown.

These counts cover dock projection. Workspace tracking can separately query the foreground monitor. Physical monitor and graphics driver timing remain unmeasured.

## Remaining qualification

Real Explorer takeover, destructive crash injection on an interactive desktop, a frozen desktop, simultaneous host and guard loss with real taskbars, physical display hot-plugging, mixed-DPI hardware and live virtual desktop switching remain unqualified. Follow the [recovery scenarios](Recovery-qualification.md) and [Windows access matrix](Windows-access.md) in a disposable environment. The [feature backlog](Backlog.md) records remaining design work.

### Native tool and destination checks

On Windows 11 Pro x64 build 26300.10253, the system directory contained `mmc.exe`, the eight console files and the three executables listed under [Administration and diagnostics](Windows-access.md#administration-and-diagnostics). The TUnit host test used a recording launcher for all eleven IDs and rejected the rest of the catalogue. This verifies routing and installed file availability. Actual interactive launch, policy and elevation behaviour remain to be qualified.

The published win-x64 `VeyloraRxCtl.exe help --json` command listed `tool <id>` and returned exit code 0. For each of `tool`, `panel`, `folder` and `settings-page`, the following eleven argument cases with `--json` returned exit code 2, status `error` and code `invalid_usage` in all 44 runs.

- Omit the ID, or supply `Device-Manager`, `native:devmgmt.msc`, `devmgmt.msc` or `C:\Windows\System32\mmc.exe`.
- Pass two arguments, `device-manager /switch`.
- Pass `--help`, `-h`, `event--viewer` or `taskbar-`.
- Pass 49 lowercase letters for `settings-page` and 33 for the other topics.

Before the parser fix, all four `--help` cases reached the transport and timed out. The client now rejects them before opening a pipe. Syntactically valid IDs still require an exact match in the requested catalogue on the host.

### Reply recovery and client input rejection

The Windows x64 Native AOT client returned exit code 2 and JSON error code `invalid_usage` for all 18 local checks below. Append `--json` to each invocation of `VeyloraRxCtl.exe`. These checks stop at client validation and require no desktop changes.

- Pass `extra` to each of `version`, `--version`, `help`, `--help`, `-h` and `status`.
- Try `unregistered-topic`, `files grid`, `files window extra` and `notify`.
- Try `folder` with no identifier, a drive root, `UPPER` and a 33-character lowercase identifier.
- Try `theme dark extra`, `layout left extra`, `displays primary extra` and `access` with 1,025 ASCII letters.

The TUnit transport tests use an isolated local pipe. The server checks the result length before allocating an encoding buffer. A result with at least 65,536 UTF-16 code units cannot fit with its JSON envelope. Smaller replies still pass through the encoded byte limit. The tests check exact fit, one byte over, allocation-free rejection at the character limit and delivery of correlated errors for both oversized ASCII and escaped Japanese results. An oversized rejection closed its connection and the next status command succeeded. The packaged probe sends requests directly to the running host. An unsupported protocol version, a long topic, missing arguments, a null element, excess arguments and an oversized argument must produce `invalid_request`. A conditional plan write must return `unsupported_revision`. An unknown topic and an extra status argument must return `unsupported`. The probe compares the saved settings and plans after rejection. The CLI tests inject malformed exchanges and check that each command is sent once.
