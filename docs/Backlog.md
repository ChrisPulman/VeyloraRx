# VeyloraRx remaining work

[Design](../DESIGN.md) · [Feature inventory](Feature-inventory.md) · [Windows qualification](Windows-access.md)

Checked items describe implemented changes. Unchecked items still require development or qualification. See the [Release evidence](Verification.md) for the measured coverage and the limits of the safe-mode checks.

## Implemented in this preview

- [x] F06. Add on-demand filename search for ready fixed, removable and mapped volumes, one shared ReactiveDB file with per-volume snapshots, bounded updates, hotplug notifications and explicit repair.
- [x] F17, F24. Add [VeyloraRx File Explorer](Files.md), virtual rows, compact and detailed views, four sort modes, in-folder filtering, file operations and the `files` client topic. Keep the native Explorer handoff.
- [x] F06, F17, F24. Open independent Explorer windows via **Window**, **Ctrl+N** or `VeyloraRxCtl files window`. Share one index and one transfer across windows and the compact panel. Add tabs, history, a places sidebar, details, sortable headers and a native file operation comparison.
- [x] F17. Discover available OneDrive locations by local folder name and show Work Folders independently. Refresh all open sidebars and drive pickers together. Read Windows availability and transfer state for visible rows. Index only fully available cloud placeholders.
- [x] F28. Measure [packed filename queries, cache reads and writes, and folder operations](Native-AOT-evidence.md#drive-search-and-folder-views) in a published Native AOT process.
- [x] F01–F03. Roll back failed takeover prerequisites and guard startup, restore on detected guard loss, and detect a missing shell even with Explorer folder processes running. Exercise these paths with isolated faults.
- [x] F03–F04. Add a per-display overflow count, an edge-triggered auto-hide dock and persisted keyboard pin ordering.
- [x] F04–F07. Group windows by application per display, show inactive pins and merge matching executable and package pins. Use application icons in the launcher, preview, switcher, shelf and dock. Read local shortcut resources on a worker and release stale handles on eviction or session change.
- [x] F06. Discover packaged apps and their localized names through Windows AppsFolder. Validate package targets before activation, load the registered icon, and replace removed entries on manual refresh.
- [x] F06–F08. Watch local roots, coalesce changes, retry watcher failures, support explicit repair, bound estimated inventory bytes, reuse unchanged metadata and check process lifetime and thread identity before window changes. Add same-app filtering.
- [x] F16–F18. Gate opt-in clipboard history on session monitoring, clear on session changes, protect unreadable shelf files and support all-day dates and daily, weekly or monthly repetition.
- [x] F06, F17–F18 and F20. Stop ranking superseded queries in blocks, recover from rejected shelf writes, roll back failed plan edits, retry timer saves and suspend metrics when no status surface is visible.
- [x] F20–F24. Add recent CPU and memory charts, settings recovery and local conflict choices, repeat protection, a searchable Windows access page, typed command validation and a bounded client deadline.
- [x] F01–F02. Replay an orphaned transaction before opening personal data, disable takeover when the health timer or startup repair fails, route a second safe launch to Reveal and add an independent guard request with completion acknowledgement. Exercise eleven recovery scenarios in the [Native AOT probe](Recovery-qualification.md#native-aot-process-probe).
- [x] F06. Cancel superseded inventory traversals, preserve dirty roots and allow the retry to publish a complete generation under sustained file changes.
- [x] F22. Require confirmation for window close and plan deletion. Pair handled panel key releases, pass through system modifiers and clear pending input on session changes.
- [x] F23. Expand the fixed Windows access catalogue to 146 actions including Explorer folders, accessibility, storage, privacy, device and Windows Update routes. Give each action a Windows symbol when no registered application icon is available.
- [x] F28. Exercise 1,024 [native preview cycles](Native-AOT-evidence.md#live-preview-measurements) using hidden windows. Measure managed allocations and operating system counters. Skip redundant updates for unchanged thumbnail placement.
- [x] F28. Add a [read-only desktop sampler](Native-AOT-evidence.md#published-desktop-sample) for CPU, memory, handles and Windows graphics objects. Record one safe-mode interval and isolated process recovery times.
- [x] F04, F21 and F27. Add the [appearance gallery](Appearance.md) and a searchable fallback. Support Windows 11, macOS 27 and Fedora 45 KDE Plasma styles in automatic, light and dark modes. Preserve the five classic settings and application icons. Use monitor-scaled geometry, grouped controls and family-specific dock indicators.
- [x] F01–F02. Latch a concurrent `--safe` or `--restore` request before the first host window exists. Check it after guard startup, after takeover and on health ticks. Preserve the journal if Windows cannot verify the expected process lifetime.
- [x] F06, F28. Cancel superseded package discovery through the provider token, preserve a complete retry and avoid resolving default folders for explicit roots. Measure the memory cost of keeping two synthetic index generations alive.
- [x] F23–F24. Resolve 20 registered Explorer destinations, use shell icons and provide `VeyloraRxCtl folder <id>`. Report `handed_off` for an accepted Explorer request and for deferred shutdown.
- [x] F24. Exercise all 32 topics and local help and version on the published safe-mode build. Confirm the Control Panel handoff and both shutdown commands.
- [x] F01–F02. Check emergency requests before probing UI health, notify the owner asynchronously across processes and release work areas before optional observers shut down. Attempt replay even when Explorer startup fails.
- [x] F06, F28. Watch for Shell changes in AppsFolder, coalesce events, merge package rows with unchanged file metadata and retain the previous index on identical input. Measure [incremental updates](Native-AOT-evidence.md#package-refresh) over 200,000 entries.
- [x] F02. Capture visible taskbar identities before takeover. Retry pending replay, then restore verified surfaces from memory and retain the journal. Retire confirmed stale windows. Exercise both failed show attempts in the native process probe.
- [x] F04. Group simple local executable shortcuts on the icon worker and retain the original launch target. Reorder the selected pin by pointer or keyboard, including in filtered results.
- [x] F07. Show a single live DWM thumbnail for a verified current-desktop window in the detail card. Release it on dismissal, page changes or loss of eligibility. Keep the application icon fallback.
- [x] F07–F08. Select one window, preview ten zones and snap on that window’s monitor. Validate the target before placement, support one-step undo and keep native Snap available.
- [x] F22–F23. Add mouse, wheel and keyboard paging to the launcher and Windows access lists. Honour the Windows wheel preference and combine high-resolution wheel deltas.
- [x] F26. Build a [portable x64 ZIP](../tools/Package.cs) from explicit publish directories, validate native headers, reject sidecar DLLs and verify the archive before replacement.
- [x] F02. Require agreement on host and Explorer process lifetimes, session, taskbar handles and roles before takeover. Check the guard before each hide. Recover a missing journal from an armed guard's verified snapshot while either process survives.
- [x] F06, F17. Watch directory moves and visibility attributes, invalidate stale descendants and scan incoming subtrees on a worker. Filter stale and duplicate entries before applying the per-query limit.
- [x] F23. Add eleven [administration and diagnostic tools](Windows-access.md#administration-and-diagnostics), resolve their installed icons on the background worker and retain Fluent fallbacks.
- [x] F23–F24. Check both pages of the eleven new tools on the published safe host. Reject a utility ID, unknown folder and raw path from the folder client.
- [x] F24. Check the pipe server session before sending a request. Verify that a mismatch sends no payload and keep the host's independent check of the client session.

## Recovery and native access

- [ ] F01–F03: qualify one session owner, default guarded takeover, `--safe`, latched Reveal/Resume, Ctrl+Shift+F11 and independent `--restore` across start, exit and interrupted startup.
- [ ] F02: prove journal intent-before-mutation, owner identity validation, original-value preservation, idempotent replay, Explorer rediscovery and UI/guard loss handling in isolated Windows accounts or VMs.
- [ ] F23: record every applicable native Windows access matrix row by OS build, edition, device capability and route; an unavailable stock feature and a failed VeyloraRx route are different outcomes.
- [ ] F22: consolidate remaining gesture, CLI and keyboard command definitions and qualify physical key handling across input methods. Keep a clickable route to every essential panel.

## Everyday desktop

- [ ] F06, F17. Qualify drive loss during a scan, network timeouts, reassigned letters and watcher overflows under sustained changes. Evaluate incremental persistence and a user-facing cache management control.
- [ ] F17. Qualify provider-only state changes, relocated Work Folders, disconnected accounts and mixed online and pinned trees on live sync clients. See the [Windows 11 menu inventory](Explorer-options.md).
- [ ] F17. Expand native multi-selection, drag and drop, folder-tree copy, Recycle Bin support, shell context menus, thumbnails, cloud activity and additional views. Keep the Windows Explorer button available.
- [ ] F17, F28. Measure cold and warm input-to-paint latency, peak memory with large directories and simultaneous index refreshes, and long-running file transfers on real devices. Evaluate paging beyond 100,000 entries and the 48 MiB packed page budget.

- [ ] F03–F04: qualify per-monitor bars, docks, fullscreen yield and DPI changes on hardware. Qualify auto-hide and overflow at monitor seams. Qualify unusual shortcut targets, attention indicators and dock previews. Evaluate drag placement alongside the pin buttons.
- [ ] F05: qualify real tray and overflow access through Reveal. Treat optional tray mirroring as additional compatibility work with independent acceptance evidence.
- [ ] F06: qualify AppsFolder delivery during real installs, updates and removals across Windows builds, handle atypical app identities and shortcut metadata, check cancellation latency during slow native calls and evaluate the optional Windows Search merge. Measure peak memory across simultaneous live inventories under churn and qualify watcher recovery on real devices.
- [ ] F07–F08: qualify grid, columns, rows and undo across desktops. Handle same-thread window reuse and unavailable identity metadata. Finish switching order and overview. Qualify live previews across desktop changes, minimized and protected windows. Qualify the zone picker with different frame sizes and scales. Preserve native Task View and Snap Assist.
- [ ] F21: expand Settings UI coverage, per-monitor profiles and validated effective layout changes. Qualify conflict handling under concurrent writers. Add future schema migrations only with compatibility evidence.
- [ ] F24: exercise persistent command variants and remaining rejection cases on published builds, check remaining Windows handoffs and qualify local transport security and deadlines.

## Controls and optional tools

- [ ] F09–F13: add direct supported device providers only where observed state, availability, cancellation and failures can be reported correctly. Preserve current Windows Settings/media handoffs.
- [ ] F14–F15: implement consent-based notification mirroring and island prioritization; preserve original notification actions, lock redaction and independent privacy indicators.
- [ ] F16: qualify text clipboard privacy flags and lock behaviour. Design image support, encryption, retention and safe paste as distinct features before enabling persistent history.
- [ ] F17: qualify file reference lifetime and native snipping; implement OLE virtual drops, annotations and picker only with bounded data and cleanup.
- [ ] F18: add time-zone selection and daylight-saving policies and accessible calendar views. Qualify recurring and all-day schedules through live clock and sleep transitions.
- [ ] F19: implement optional weather/HTTPS calendar feeds with consent, attribution, bounded parsing/recurrence, timeouts and protected private URLs.
- [ ] F20: measure idle power and battery use for the 30-reading history and add opt-in external agent/usage summaries without keys, command history or transcripts.

## Presentation, delivery and release evidence

- [ ] F27: qualify native edit input, keyboard order, IME, text scaling, mixed DPI, high contrast, RTL and screen readers. Implement UI Automation patterns for custom controls.
- [ ] F27: evaluate Direct2D/DirectWrite against the current GDI owner drawing using real latency, memory and accessibility evidence.
- [ ] F25: verify the published Native AOT shell and client on a clean machine without a .NET runtime.
- [ ] F26: implement signature/publisher verification, recovery before version change, rollback and uninstall cleanup. Automatic update preference does not constitute an updater.
- [ ] F28. Measure end-to-end startup, panel, search and real recovery latency. Extend short samples to sustained idle and churn runs with allocations, private commit, native and GPU resources and retention plateaus.
- [ ] F01–F28: use TUnit tests and TUnit assertions through Mtpunittestmcp for automated checks; use CodexComputerRun for desktop checks. Retain build/configuration and actual results. Fix source issues rather than suppressing diagnostics; obtain the user's choice where alternatives need a decision.

Release qualification requires a working recovery route and native Windows access for every supported configuration. Open performance, accessibility, deployment or recovery gates remain visible until backed by evidence.
