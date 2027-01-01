# VeyloraRx design specification

**Status** · Implementation exists under `src/`. The current shell uses native HWNDs, native controls and GDI owner drawing, with a guarded recovery process and native Windows handoffs. Sections 3–10 describe the target architecture and qualification requirements; they are not a claim that every contract is implemented. See the [feature inventory](docs/Feature-inventory.md) and [remaining work](docs/Backlog.md) for the implementation boundary. Default launch requests guarded takeover; `--safe` keeps Windows controls visible, `--restore` provides emergency recovery, and Ctrl+Shift+F11 reveals Windows controls.

VeyloraRx is a Windows 11 desktop shell written in C# and published with .NET 11 Native AOT. It provides a dock, a configurable bar, unified search, window switching, quick controls and a command interface. Users can return to the original Windows controls at any time without signing out.

| Design record | What it defines |
|---|---|
| [VeyloraRx feature inventory](docs/Feature-inventory.md) | Product feature scope, implementation evidence and native alternatives |
| [VeyloraRx backlog](docs/Backlog.md) | Remaining architecture, integration and release qualification work |
| [Windows access and recovery](docs/Windows-access.md) | Required native routes, keyboard ownership, failure handling and qualification matrix |
| [Native AOT evidence and performance plan](docs/Native-AOT-evidence.md) | Package experiments, reproducible probe, budgets and measurement procedure |

## 1. Decisions and scope

Two user decisions govern the design.

1. **Take over by default.** Keep Explorer running as the Windows shell. Replace the visible controls VeyloraRx can reliably own. A persistent **Show Windows controls** action gives the user the Windows desktop back until they choose **Resume VeyloraRx**.
2. **Ship without extra DLLs.** Build the reactive core on `ReactiveUI.Primitives`. Call Windows directly from source-generated or explicitly typed C# interop. Do not reference the Windows desktop wrapper in the shipping graph. Keep its central pin intact.

VeyloraRx owns its C# implementation, branding, configuration and release process. Preserve useful desktop workflows and native Windows access routes. Unsupported or private Explorer behaviour must not become a prerequisite for recovery.

**Proposed baseline.** Windows 11 x64, standard user, per interactive session, portable deployment first. Qualify current serviced Windows 11 Home, Pro and Enterprise builds individually. Add native ARM64 after a separate publish and hardware qualification. Do not assume an x64 run proves ARM64 support. Keep the default desktop, file manager, secure desktop, app activation, Windows services and sign-in startup processing under Windows control. No replacement of Winlogon, Explorer termination, service installation or administrator requirement for the shell.

**Definition of complete.** Every F01–F28 workflow has a passing acceptance case or an explicitly recorded alternative route. A native handoff counts for Windows access. It does not count as implemented VeyloraRx feature coverage. Track those two results independently. Any installed Windows feature reachable before takeover must remain reachable, including features unknown to the VeyloraRx catalogue. The final route is always the real Windows desktop through Reveal. Do not advertise complete parity before the [matrix](docs/Windows-access.md) passes.

## 2. Runtime and dependency budget

[Directory.Build.props](Directory.Build.props) sets `net11.0`, AOT compatibility analysis, unsafe support, nullable checks, runtime async, invariant globalization, workstation/concurrent GC and warnings as errors. Preserve these defaults. Windows-facing projects override the TFM to `net11.0-windows`. Set `PublishAot=true` on shipped executables and publish by RID. `IsAotCompatible` alone does not produce a native executable. Keep core algorithms free of platform types.

| Pin in [Directory.Packages.props](Directory.Packages.props) | Intended use |
|---|---|
| ReactiveUI.Primitives 11.2.0 | Reactive state and UI signals. Includes transitive Primitives.Core and ReactiveUI.Disposables. |
| ReactiveDB 0.1.0-alpha.2 | Drive search persistence. Keep the database and serialization on the worker and query published packed pages in memory. |
| ReactiveUI.Primitives.Async 11.2.0 | Available for a proven asynchronous observable boundary. Use normal cancellable BCL I/O first. Add a reference only if it simplifies a measured pipeline and passes publish checks. |
| CP.ReactiveUI.Primitives.Windows 3.0.0 | Unreferenced in delivered projects. The successful theme probe also published six DLLs totalling 8,398,488 bytes. |
| TUnit 1.96.0 and Microsoft.Testing.Extensions.CodeCoverage 18.12.0 | Test projects and coverage only. All assertions use TUnit. |
| BenchmarkDotNet 0.15.8 | Development benchmarks only. Validate findings in an actual native executable. |
| Roslynator.Analyzers 5.1.1 and StyleSharp, PerformanceSharp, SecuritySharp 5.6.2 | Existing private build analysis. Resolve issues in source. |
| MinVer 8.0.0 and SafeSign.Providers 1.5.0 | Conditional Git versioning as configured. Evaluate the signing provider only in the release pipeline. Keep credentials and signing libraries out of the app. |

No new runtime NuGet packages, managed UI framework, dynamic assembly discovery, JavaScript engine, bundled browser, native helper library or background service. The .NET SDK, Windows SDK and native linker are build prerequisites. The machine supplies Windows DLLs. [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) still includes managed runtime facilities and garbage collection. Measure both managed and unmanaged memory.

The chosen [packaging probe](docs/Native-AOT-evidence.md) produced a 1,259,520-byte executable and a separate PDB. It verified a real User32 read through `StateSignal<int>`. Publish success for the complete shell remains an implementation gate.

## 3. Composition and process model

Use a small number of assemblies with feature folders. Compose sealed services, platform adapters, state owners and presenters explicitly at startup. A presenter converts current state to layout inputs and maps UI actions to typed commands. A renderer only draws. Avoid a general-purpose container, reflection-based bindings and a hierarchy of window subclasses.

| Target composition (goals; actual feature projects are listed in the inventory) | Target and dependencies | Responsibility |
|---|---|---|
| `src/VeyloraRx.Core` | `net11.0`, Primitives | State, command policy, settings schema, layout math, search, timers, colour and capability contracts. No direct Windows imports. |
| `src/VeyloraRx.Windows` | `net11.0-windows`, Core | Native declarations, event sources, handle owners, shell and device adapters, drawing backend, UI Automation, recovery operations. |
| `src/VeyloraRx` | Windows `WinExe`, Core and Windows | Composition root, message pump, feature presenters, interactive shell, `--guard` and `--restore` entry paths in the same executable. |
| `src/VeyloraRxCtl` | Optional Windows console AOT executable | Scriptable client for the F24 surface. Share typed wire contracts and validation. Do not initialize the renderer, hooks or a second owner. |
| `tests/VeyloraRx.Tests` and `tests/VeyloraRx.Windows.Tests` | Matching TFMs, TUnit | Deterministic model tests and isolated Windows integration tests. |
| `benchmarks/VeyloraRx.Benchmarks` | Development only | Benchmarks and a separate AOT measurement entry point. |

The baseline desktop needs one executable on disk. The guard is a second instance of it with a small, independent composition root. Offer the optional console client for terminal wait, exit-code and pipe semantics. Both executables must pass the same zero-DLL gate. No feature may require the CLI to recover.

```text
Windows callbacks     UI input       CLI request       Provider completion
        │                 │               │                      │
        └─────────────────┴───────────────┴──────────────────────┘
                        typed bounded ingress
                                  │
                      shell STA and command policy
                         │                   │
                  state transitions      effect requests
                         │                   │
                 Primitives signals     native and I/O workers
                         │                   │
                 view projections       versioned replies ──► ingress
                         │
              dirty regions and accessibility events
                         │
              HWND surfaces; GDI now, Direct2D/DirectWrite goal

     independent guard ◄── health and ownership ──► recovery journal
```

### Ownership and lifetime

- **Session** owns the guard handshake, instance lock, journal, dispatcher, monitors, command table, capability state, input policy and provider registry. Open the command surface and recovery path before acquiring Explorer surfaces.
- **Monitor** owns a stable display identity, work area, DPI, bar and dock HWNDs, activation edges, layout and damage. A topology change creates a new generation. Retire old views and release their resources on the UI thread.
- **Panel** owns focus, selection, pointer capture, transient data, thumbnails and subscriptions. Closing releases input immediately. A closing animation may retain only drawing data. Ignore late work for a retired panel generation.
- **Provider** owns a native registration or worker for each underlying data source. Reference-count demand across panels, visible bar items and required background tasks. Detaching a view cannot terminate another view’s feed. The last consumer releases resources unless an explicit service such as a timer still needs them.

## 4. Reactive contracts and scheduling

Use `ReactiveUI.Primitives.Signals.StateSignal<T>` as private, single-writer current state and expose `IObservable<T>` from `Changed` plus a read-only snapshot. Version 11.2.0 emits the current value to new subscribers and notifies on every assignment, including equal values. Compare cheap values first. Use `DistinctUntilChanged` on derived values where it avoids work. Compose low-frequency projections with `Select` and `CombineLatest`, supplying an explicit initial loading or unknown state for every input. Store subscription disposables in the owning scope and dispose them on the owning thread.

| Contract | Data and rule |
|---|---|
| `ShellMode` | Starting, preparing, takeover, revealing, native, recovering, stopping. A session generation invalidates every older command and completion. |
| `CapabilityState` | Feature ID, route, availability, reason, last successful sample, freshness and generation. Differentiate absent hardware, denied, unsupported, pending, stale and failed. |
| `WindowKey` | HWND-sized value at the Windows boundary, process ID and observed lifetime generation. Validate identity again at action time. Reused handles must not inherit old commands. |
| `ShellCommand` | Stable action ID, origin, typed target, bounded payload, generation and correlation ID. Command events are never replayed to late subscribers. |
| `EffectResult` | Correlation and generation, confirmed state or failure, native error code and fallback route. Separate requested, pending and observed values. |
| `ViewDelta` | Surface ID, changed property mask, stable affected item keys and damage bounds. Large lists publish a version or bounded edits, never a full clone on pointer movement. |

**Example flow.** A volume drag updates the visible thumb immediately. Post the latest requested value to the endpoint worker at most once per frame, always flushing the final value. Direct endpoint notifications and the completion both feed the same reducer. Only the current endpoint generation may clear pending state. A disconnect cancels the write and displays the new device or a Windows route. One confirmed change updates the bar, mixer, OSD and accessible value without another device read.

### Execution lanes

1. **UI STA.** A Win32 message pump owns windows, OLE drag/drop, input focus, reducers, state publication, device-dependent render resources and accessibility projections. Install a pump-backed synchronization context before creating `SynchronizationContextSequencer`. Use `ObserveOn` at low-rate boundaries. An immediate sequencer cannot marshal to the UI. Never wait synchronously for a worker to call back into the STA.
2. **Native ingress.** Hooks must perform a bounded classification and handoff. For high-rate events use preallocated value records and coalesce by key before any observable publication. Use one posted wake-up per pending batch. Clear the pending flag and recheck the queue to avoid a lost wake-up. Initially limit the drain to 128 records or 2 ms per turn. Repost if needed so painting and input still run.
3. **Workers.** Use bounded concurrency for enumeration, indexing, I/O and device queries. Initialize COM on dedicated workers as required. Use a pumped STA for shell operations that require one, MTA for eligible device work and a serial lane for clipboard operations. Cross apartments with copied data or properly marshalled references. No raw COM pointer borrowing across threads. Blocking devices cannot occupy the UI lane.
4. **Backpressure.** Start with 256 ordered command slots and a separate coalescing store for sampled values. Never overwrite user commands. Reject excess CLI work as busy and pass through unclaimed keyboard input. A lost inventory event schedules one reconciliation scan. Bypass both queues for independent guard recovery. A provider error updates that capability and can retry with bounded backoff. Never terminate the shell’s shared state streams for a recoverable error.

**Hot-path rule.** Publish semantic changes only. Keep pointer coordinates, frame timestamps, hit maps, keyboard state and mutable animation slots in the component that consumes them. Use value records, contiguous buffers, cached static callbacks and spans for invariants that survive profiling. Avoid boxing, per-frame LINQ, captured delegates, temporary strings, tasks per event and rebuilding subscriptions. Return rented data in `finally`, clear sensitive buffers and do not let an observer retain a pooled array past its lease.

## 5. Windows and presentation architecture

### Interop policy

Put `LibraryImport` declarations on internal partial native methods classes with a System32 search policy for Windows libraries, explicit UTF-16, correct widths, packing, last-error and HRESULT handling. Use `nint` for handles and pointers. Use compile-time bindings to approved OS entry points and probe optional exports before enabling their feature. Use typed safe handles for owned resources and explicit borrowed-handle types for Explorer and app windows. Release each object with its matching API on its owning thread. Do not close a borrowed handle.

Use the SDK’s [source-generated COM interfaces](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/comwrappers-source-generation) for supported IUnknown contracts. Where necessary, keep small, audited C# ABI bindings behind adapters with interface IDs, vtable order, calling conventions, buffer lifetimes and ownership documented from Windows SDK headers. Test QueryInterface, errors and release paths per architecture. Static unmanaged callbacks catch errors before returning across the ABI and schedule recovery outside the callback. Keep callbacks rooted until registrations are fully removed.

Windows Runtime features such as media sessions, Bluetooth pairing, OCR and notifications need a separate AOT proof for activation, strings, interface identity, asynchronous completion, cancellation and apartment lifetime. Use direct OS ABI only where supportable with existing references. Keep portable native handoffs functional without any WinRT projection package. No runtime COM automation, dynamic assembly loading, expression compilation or reflection-driven serialization. Use explicit UTF-8 readers and writers or source-generated `System.Text.Json` contexts with bounded inputs.

### Layout, rendering and accessibility

- Set [per-monitor DPI awareness v2](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows) before creating HWNDs. Layout in device-independent units. Convert shared edges once to physical pixels. Handle `WM_DPICHANGED`, monitor and work-area changes, resume and theme events. Clamp popups to the originating monitor, falling back to the pointer then primary display.
- Use native non-activating tool windows for bars, overlays and previews. Use an activating popup for selection or typing and a normal resizable top-level Settings window. Store prior foreground and focus, return them on cancel only if the user has not switched elsewhere. Keep uncovered gaps click-through. Avoid permanent fullscreen transparent windows.
- Register reserved edges through [SHAppBarMessage](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shappbarmessage). Negotiate new, query, set and remove per monitor, handling position changes without resubmitting identical rectangles. A floating, hidden or empty bar does not reserve space. Edge sensors use native hit regions. Stop tracking once hidden. A fullscreen app yields only its own monitor’s surfaces.
- The current implementation uses GDI owner drawing and native controls. The target renderer uses Direct2D and DirectWrite on a reusable premultiplied BGRA surface backed by a DIB and a layered HWND. Use WIC for scaled image decoding. Compare this path with hardware-backed composition on representative displays before adding a second renderer. Keep DWM previews on a compatible opaque destination when necessary. A 3840×2160 four-byte surface costs about 31.6 MiB before buffering. Limit the size and lifetime of captures and full-screen surfaces.
- Cache fonts, text layouts, paths, brushes and icons by scale, theme and device generation. Invalidate only old and new bounds. Rebuild device-dependent data after device loss. Use one refresh-paced frame request while any visible animation is active, with a shared monotonic timestamp. Sleep at rest and on display-off. Respect reduced motion, high contrast, text scaling, transparency and power policy. Use a solid fallback when glass is unavailable.
- Layout produces shared hit-test, keyboard and accessibility nodes. Implement a [UI Automation fragment provider](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-serversideprovider) with stable runtime IDs, names, roles, bounds, state, focus, navigation and relevant Invoke, Toggle, Selection, ExpandCollapse, RangeValue, Scroll and Value patterns. Expose only visible or virtualizable items. Coalesce change events. Prefer a native Unicode edit control for search and text entry to preserve IME, selection, caret, clipboard and assistive behaviour. Password inputs must never expose values.
- Use a visible focus ring, predictable Tab and Shift+Tab order, spatial arrows, Enter/Space, menu key or Shift+F10, and Esc to back out one layer. Include keyboard alternatives to dragging and non-colour status indicators. Use system fonts with fallback, original VeyloraRx iconography and contrast-tested palettes. With invariant managed globalization, use Windows locale, time-zone and date formatting APIs for displayed values. Keep persisted identifiers and numeric formats culture independent. Test non-Latin names, RTL, combining marks, emoji and keyboard layout changes.

## 6. Feature behaviour and algorithms

The [inventory](docs/Feature-inventory.md) defines the detailed functional scope. These shared rules govern implementation across panels.

### First use and default desktop

The initial desktop has a top bar, a bottom dock and the user's existing desktop in between. By default each monitor receives its own bar, dock, task list and appbar reservations. Primary mode keeps both strips on the primary screen. Active mode follows foreground changes. The shared launcher follows the invoking bar or pointer. All geometry uses signed physical coordinates and per-monitor DPI. An uncovered desktop click belongs to Windows.

```text
┌ Desktops · Active app ─── Clock and live items ─── Windows controls · Tray · Status · Bell ┐
│                                                                                            │
│                             Windows desktop and applications                               │
│                                                                                            │
└                    Start / Search · Pins · Running apps · Shelf when used                  ┘
```

On first start, explain the recovery shortcut and let the user try Reveal immediately. Offer read-only discovery of existing pins and a separate confirmation to copy selected pins. Never remove Windows pins. If pin discovery is unavailable, provide All Apps and a Pin action. Keep sign-in startup, network services, clipboard history, account integration and notification reading independently selectable.

Clicking the same opener toggles a panel. Opening another primary panel closes the previous one and transfers focus directly. A nested detail, context menu or confirmation first returns to its parent. Settings remains a separate window. A shortcut selects the monitor under the pointer when its opener appears on more than one display. Clamp to the available work area and keep the selected item in view. Focus and hit targets must work before the opening animation ends.

Use shared layout tokens for spacing, text, colour, corners and focus. Start with a 40 DIP bar, 56 DIP dock, 8 DIP outer gap and a 640 DIP maximum launcher width. Adapt to text scale, touch targets and constrained work areas. Switch long lists to scrolling and virtualize offscreen rows. At narrow widths collapse optional detail before moving lower-priority actions to overflow. Keep **Show Windows controls** and a keyboard-accessible entry to search reachable at every width.

### Takeover and command routing

Launch under a session lock, arm recovery and paint a usable desktop before touching Explorer. Implement the [takeover protocol](docs/Windows-access.md#ownership-failure-and-recovery-protocol) as an explicit transaction. Separate desired settings from effective ownership per surface. Releasing VeyloraRx to Windows is always available, even with an empty bar or corrupt settings. Keep a non-removable recovery entry on any remaining primary surface. If no such surface survives, reveal Windows.

One compiled command table feeds search, shortcuts, gestures, context menus, settings, automation and CLI. Each descriptor contains stable ID, display resource, aliases, allowed origins, target type, availability, confirmation policy, suggested keys and native fallback. Carry the target observed before opening a panel. Validate again before acting. Confirm force quit, sign-out, restart, shutdown, destructive clears and uninstall against the precise target. A stale selection or expired confirmation cancels. Never force-terminate Explorer or a system component. User cancellation is a normal outcome.

Evaluate each proposed command chord against the Windows access matrix. Default to Win tap and Win+S for search where supported. Keep Win+R for Windows Run. Take Win+A/N/Tab/V/Z/X, dock digits, arrows, show desktop, Alt+Tab and same-app switching only when the corresponding replacement and Reveal are ready. Preserve all unassigned and protected combinations. Track physical left/right modifiers, repeats and consumed key pairs independently. Clear stale states on session changes. Never use input logging to diagnose routing. Precision gestures are optional if Windows would also act on them. Do not change global touchpad settings for an unsupported gesture.

### Workspace ownership and placement

A layout change coalesces display, theme, power, DPI and work-area messages on the owning STA. VeyloraRx retains the primary window identity used for guard notifications. It releases surplus child windows and appbars on topology changes, recalculates control edges from the full device rectangle and refreshes DPI-specific GDI resources. Compact, Balanced and Spacious use 36, 46 and 56 logical pixels for the bar. The details card collapses below 670 × 460 logical pixels. A compatible bitmap is reused until the panel resizes or changes palette.

VeyloraRx uses [IVirtualDesktopManager](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ivirtualdesktopmanager) to check membership and move its own surfaces when the active desktop changes. Windows provides Task View, desktop creation and next/previous desktop shortcuts. A denied handoff creates an alert with a native fallback. Windows retains control of user desktop membership.

Columns, rows and grid target the launcher's monitor. Capture eligible windows on the current virtual desktop, preserve each placement and validate window ownership before applying the new bounds. Adjacent tiles share an integer perimeter. Restore only matching targets from the last successful arrangement in this session. Individual applications can enforce their own minimum sizes.

### Windows, apps and search

[Files and connected drives](docs/Files.md) describes the implemented file browser, single shared ReactiveDB file with volume-specific keys, worker ownership, memory limits and operating system handoffs. Broader discovery and optional provider targets follow.

The current preview requests an application icon only when a visible row, preview or dock button needs it. A single worker tries the window and its class first, checking the owner before and after copying borrowed handles. It then tries local executable, DLL or ICO resources, including icon locations in supported shortcuts. Windows file-type icons and built-in symbols provide fallbacks. Shell links are read as bounded data without launching their targets. Paths on network drives or containing reparse points are skipped.

On startup and manual repair, the search worker enumerates up to 8,192 entries from the user's Windows AppsFolder. It reads localized display names and validates the package family, publisher and application components of each identity. Only launcher results can enter the AppsFolder activation path. A missing provider leaves local file and shortcut search available. Folder watcher refreshes retain the installed inventory. Explicit repair rebuilds it to remove stale applications. The dock matches a packaged pin by application ID and a file pin by executable path. The icon worker obtains package icons from Windows using an absolute shell item identifier list and releases it after lookup.

The UI shares up to 128 pending and completed requests keyed by source, process lifetime, thread and physical size. Repaints use a borrowed reference to an owned safe handle. Eviction, session changes and shutdown detach pending work, so the worker releases late results. Cache hits expire on a later draw after two minutes and failures retry after 15 seconds. The entry count limits handle use. The byte budget below still needs native resource measurements.

Subscribe to foreground, window lifetime, title and visibility changes before the initial enumeration. Merge events through the same reducer. Filter invisible, cloaked, helper, tool and owned windows with explicit app-window overrides. Exclude VeyloraRx transient HWNDs while including Settings. Track real window generations, activation order and a stable identity using explicit app IDs first and normalized executable plus launch identity second. Keep distinct installed web apps and combine ordinary windows. Avoid title-only identity. Store icon and preview references separately from window facts.

Capture a stable switcher ordering at entry, remove destroyed windows and retain the selected identity during filtering. Start on the previous window, reverse on Shift, commit on Alt release or Enter and cancel on Esc. Match one application for the same-app chord. DWM thumbnails live only for the visible cards. Hover and pointer reveal must not activate a window. Snap uses the work area, one set of rounded boundaries, minimum-size constraints and DWM visible-frame offsets. Return to native placement when requests are denied.

| Input | Result policy |
|---|---|
| Empty | Alphabetical, virtualized All Apps. Pinned apps remain independently addressable. |
| Plain text | Combine app and file scores with command and settings results. Recognize local arithmetic, explicit timer/weather requests, eject candidates and approved web addresses. Web search runs only on selection. |
| `>`, `/`, `@`, `,` | Commands, files, open windows, Windows and VeyloraRx settings respectively |
| `=`, `;`, `#`, `+`, `?` | Calculator, clipboard, themes, local tasks/events and prefix help respectively |

1. Enumerate the Apps folder and configured known folders on workers. Launch shortcuts through shell verbs and packaged apps through [IApplicationActivationManager](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-iapplicationactivationmanager) where supported. For ambiguous uninstall targets open Installed apps. Never execute a result merely because it was indexed.
2. The current discovery defaults are 24 directory levels, 200,000 names and a 128 MiB estimated inventory budget. This estimate covers retained entries. Temporary generation and watcher memory are measured separately. A 100 ms debounce coalesces changes. The Refresh apps and files command also retries missing roots. Prioritize known user folders. Skip hidden data, build output, dependency caches, loops and unavailable locations. Keep paths in shared tables, original names and normalized matching data in packed slabs, plus offsets and folder IDs. Bound by bytes as well as count. Preserve original Unicode spelling independently of folding. Avoid forcing cloud files to download. Watch before scanning, refresh only dirty roots and recover from watcher overflow by rescanning.
3. Keep an immutable generation per root. Publish a replacement atomically and release old buffers after readers finish. Rank exact, prefix, word, substring and initials matches in that order. Evaluate initial app, command and settings bonuses of 150, 100 and 50 over file matches. Break ties by shorter name then stable identity. Use fixed top-K scratch space for 24 mixed or 60 files-only candidates and create display strings for winners.
4. Start local matching on each committed edit without blocking UI input. Keep one latest query per panel. After 140 ms of quiet request indexed Windows results through an optional provider. Late results must match panel, query and index generations. Merge by canonical target, preserve selection and keep web search last unless the input is an explicit URL. Handle disabled indexing and inaccessible paths without retry storms. Use a bounded arithmetic parser with explicit operators and functions, never a scripting engine.

### Controls, notifications and tools

| Subsystem | Implementation contract |
|---|---|
| Devices and controls | Compose tiles from one descriptor and one underlying provider per feature. Cache last valid values, reconcile after mutation and give slow operations cancellable progress. Use Core Audio endpoint and session notifications, native WLAN, power notifications, monitor configuration and display APIs. Query expensive lists on demand. Use Windows for unsupported default output, HDR, Bluetooth, hotspot, power policy or night light controls. |
| Alerts and island | Distinguish local messages, OS notifications and application activation. Subscribe only after consent. Seed the current list silently, reconcile by stable source and ID, redact on lock and release content on revocation. Windows owns original toast actions. VeyloraRx DND affects VeyloraRx banners. Never mute system safety alerts. Render privacy indicators independently of the two priority slots. |
| Clipboard and shelf | Inspect private-format flags before reading payloads. Respect `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore` and a zero `CanIncludeInClipboardHistory`. Skip files in history. Validate format sizes and image dimensions before decoding. Track sequence numbers for self-writes. Paste only into a still-valid target, otherwise offer Copy. Store file references separately from owned virtual drop content and accept successful OLE drop effects before removing references. |
| Capture and picker | Delegate screen snipping and recording. Use a transient clipboard picture card when enabled. Store annotation strokes for undo and rasterize only on output. Snapshot only required displays or regions, use physical coordinates, respect protected surfaces and drop pixels on cancel or lock. Define picker output as display-referred sRGB, with explicit HDR limitations. |
| Time and feeds | Persist active timers as UTC deadlines and paused durations. Recompute after sleep and clock changes. Store local appointments with zone and all-day semantics. Bound iCalendar recurrence by requested interval and occurrence count. Support daily, weekly, monthly, yearly, interval, end/count, day filters and exclusions. Report unsupported rules. Cache weather by opted-in place and units with provider attribution and stale time. |
| Widgets and agents | Sample visible CPU, memory and throughput widgets together at most every two seconds, disk space every 30 seconds, with two minutes of ring history. Device-use signals remain separate. Accept user-enabled, size-limited agent status and usage summaries. Do not collect keys, transcripts or command history. No background assistant process. |

## 7. Configuration, persistence and privacy

Use one editable UTF-8 JSON settings file with an explicit AOT-safe converter. The implemented schema is flat, case-sensitive camelCase JSON. Missing fields retain compiled defaults. Nested layout, privacy or recovery objects are not part of schema version 1. The current serializer ignores unknown properties; they do not enable features and are not preserved by a save. Unsupported schema versions and malformed settings are rejected without replacing the file.

The default document corresponds to `src/VeyloraRx.Settings/UserSettings.cs`:

```json
{
  "schemaVersion": 1,
  "takeover": true,
  "theme": "System",
  "layout": "Balanced",
  "displays": "All",
  "pins": [],
  "clipboardHistory": false,
  "dockEdge": "bottom",
  "showClock": true,
  "dockReserve": true,
  "dockAutoHide": false,
  "barEdge": "top",
  "revealShortcut": "Ctrl+Shift+F11",
  "windowsIndex": true,
  "notificationAccess": false,
  "automaticUpdates": false
}
```

Density values are `Compact`, `Balanced` and `Spacious`. Display modes are `All`, `Primary` and `Active`. Validation accepts schema version 1, the exact [theme identifiers](docs/Appearance.md#command-line), the four edge names `top`, `bottom`, `left`, `right` and the fixed recovery shortcut. Pins must contain at most 256 nonblank identities, each no longer than 4,096 characters and unique ignoring case. Files are bounded to 1 MiB. Saves use a same-directory temporary file, flush, atomic replacement and `.bak` retention. A byte revision check rejects external edit conflicts until explicit reload or approved overwrite. A failed startup read preserves the primary file, validates the backup and falls back to defaults if necessary. Either fallback disables takeover. A conflicting local edit offers cancellation first, reload or explicit overwrite. IPC cannot authorize replacement. There is no automatic file watcher or cross-process writer lease in `SettingsStore`.

Presence of a setting does not establish a provider. `windowsIndex`, `notificationAccess` and `automaticUpdates` are stored preferences; Windows Search integration, notification mirroring and update delivery still require implementation and qualification. Auto-hide, arbitrary bar layouts and per-monitor preferences remain goals. The current UI exposes a subset of preferences. The following storage table and privacy contracts describe the target lifecycle, not a claim that all stores exist. Current plans and shelf references are JSON files in the local VeyloraRx data directory; text clipboard history is held in memory. Use `control` as the public status-cluster ID and `restart-veylorarx` for an application restart command, distinct from restarting Windows.
| Store | Contents and lifecycle |
|---|---|
| `%APPDATA%\VeyloraRx\settings.json` | Preferences, layout and references to local accounts. No credentials, private calendar URLs or user clipboard data. Debounce watcher bursts and skip self-generated versions. |
| `%LOCALAPPDATA%\VeyloraRx\state` | Per-user plans, timers, validated local preferences and onboarding state. Separate trusted recovery state by logon session. Recompute stale hardware identities on launch. |
| `%LOCALAPPDATA%\VeyloraRx\recovery` | Session journal, uncompleted operations and last failure. Restrict access to the user, validate owner identity and keep recovery schema backward compatible during upgrades. |
| `%LOCALAPPDATA%\VeyloraRx\clipboard` | Opt-in encrypted entries and side data. Begin with 200 unpinned entries, 30 days and a 512 MiB total quota. Pins bypass age and count, never the byte ceiling. Prompt when pinned content prevents retention. |
| `%LOCALAPPDATA%\VeyloraRx\shelf` | Persistent references and separately named owned temporary data. Limit bytes, validate ownership and keep files until external consumers finish. Never follow links during cleanup. |
| `%LOCALAPPDATA%\VeyloraRx\cache` | Rebuildable bounded icons and optional feed caches. Default to an in-memory filename index. Never persist notification text, one-time codes or raw screen buffers here. |

**Writes.** Serialize writers. Validate ranges, monitor fallbacks, enum values, duplicate item IDs, key conflicts and recovery reachability. Write a temporary file in the same directory, flush and atomically replace while retaining a last-good copy. Surface malformed input with the failing field. Apply a validated diff on the UI lane. Undo a failed ownership change, retain working controls and report the requested and effective values. Reset and undo operate through the same path. Conflicting external edits require an explicit reload or overwrite choice.

**Privacy.** Local operation by default. Enable network requests only for a selected web result, configured weather or HTTPS calendar, and explicitly requested updates. Use bounded reads, timeouts, redirect validation and cancellation. Never put secrets in query history, command arguments, diagnostic events or crash reports. Use user-scoped [Windows data protection](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) for sensitive local data and private feed URLs. This does not isolate data from other programs running as that user. Fail closed if protection fails. Provide separate actions to stop capture and erase stored history. Clear ephemeral sensitive views on lock and session change.

## 8. CLI and local protocol

The `VeyloraRxCtl.exe` client recognizes the topic vocabulary grouped below, including `reveal`, `resume`, `restore` and `diagnose`. `help` and `version` are always local. The built-in recovery entry point `VeyloraRx.exe --restore` runs independently of the pipe and settings file. After a bounded window notification it can wake the guard directly using the session journal’s named event. The guard revokes takeover before restoring visibility and acknowledges completion after cleanup. The requester checks the journal separately. Startup attempts the same repair before loading personal data. A second `--safe` launch requests Reveal. A failed repair or missing health timer keeps the host alongside Windows. See [recovery qualification](docs/Recovery-qualification.md) for the boundaries of the process tests.

| Group | Implemented topics |
|---|---|
| Session and discovery | `status diagnose stop quit reveal restore resume keys` |
| Preferences | `settings theme layout displays` |
| Interactive panels | `run search apps windows switch controls access layouts clipboard shelf calendar help-panel performance files` |
| Windows destinations | `folder <id>` |
| Plans and alerts | `plans timer todo event notify notifications` |
| Dock and power | `dock pins power` |

`access` accepts an optional filter. The command opens a panel and leaves the Windows action to the user. Success confirms that the shell dispatched the request. It cannot establish completion of an operation inside another application. The client bounds each transport attempt to five seconds and reports timeout, access denial and unavailable service separately. It never retries an uncertain write automatically.

```csharp
using System.Diagnostics;

// Run from a C# utility after publishing the executables.
using var status = Process.Start(new ProcessStartInfo("VeyloraRxCtl.exe")
{
    UseShellExecute = false,
    ArgumentList = { "status", "--json" }
});
status?.WaitForExit();

// Emergency recovery is independent of the command pipe.
using var restore = Process.Start(new ProcessStartInfo("VeyloraRx.exe")
{
    UseShellExecute = false,
    ArgumentList = { "--restore" }
});
restore?.WaitForExit();
```

Use explicit launch and settings handling when the shell is stopped. Read-only and validated offline settings changes take the same writer lock. Hardware commands may use a local adapter when ownership is unambiguous. A missing live panel returns `not_running` with a suggested launch command. Expose PATH and shell completion as explicit user actions. Do not modify a shell profile on startup.

- Use a local, versioned named pipe per logon and session with an explicit [access-control list](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights), first-instance protection, remote clients rejected and matching client/session checks. Run at normal user integrity. No elevation broker.
- Frame one request and response per connection with a 32-bit little-endian byte length and UTF-8 generated JSON. Start with 64 KiB maximum per frame, eight concurrent clients and five-second transport deadlines. Page larger lists with opaque continuation IDs. Reject invalid lengths before renting buffers.
- Requests contain `version`, `requestId`, `command`, typed `arguments` and optional `expectedRevision`. Replies contain `requestId`, `status`, `revision` and either `result` or `error` with a stable code and safe explanation. Report delegated actions as `handed_off`. Do not imply the user finished an operation in Windows. Use explicit pending IDs for longer operations. Never replay a destructive action after a timeout.
- Exit 0 means the defined action succeeded, 1 means operational failure and 2 means invalid usage. JSON mode emits one machine-readable envelope. Do not emit notification text, clipboard payloads, passwords or private feed URLs. Restrict destructive commands to explicit confirmation for the same action and target. Handle administrator requests through the OS consent UI.

## 9. Resource budgets and servicing

Follow the [measurement plan](docs/Native-AOT-evidence.md#performance-acceptance-plan). Initial targets include zero managed allocations for warmed input decisions, hit testing and animation steps, p95 local ranking within 16 ms over 200,000 names and combined shell plus guard private commit up to 64 MiB in the base scenario. Measure the index separately. These targets require evidence from published binaries.

Start with lazy creation for large panels, pre-size frequently reused collections and cap caches by decoded bytes. Use an 8 MiB icon cache and a 4 MiB reusable text/geometry cache as initial soft budgets. Evict on memory pressure, scale change and prolonged inactivity. Track graphics memory separately. Release oversized capture and overview buffers promptly. No forced collections, artificial working-set floors or blanket prewarming. Warm a specific panel only after measuring first-use latency and the total memory cost.

**Release.** Produce a portable, per-user artifact and a separately qualified signed install option. Publish from a clean directory, check all outputs and recursively reject DLLs in the distribution. Keep symbols offline. Verify no runtime installation is required on a clean Windows machine. Sign in CI, verify trust and the expected publisher through [WinVerifyTrust](https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust) and certificate policy before activation. A matching download checksum alone is insufficient.

**Updates.** Manual by default. Optional scheduled checks may stage a verified newer build while idle, outside fullscreen, with no active capture or drag. Restore Windows, flush data and close the owner before switching versions. Keep one previous signed version and compatible state. Require the new UI and guard to acknowledge readiness, then observe health before retiring rollback data. On failure restore Windows first, revert once and quarantine the failed version. Portable installations offer a verified download and explicit replacement. On uninstall restore first and offer a separate user-data cleanup choice.

## 10. Implementation order and release gates

| Stage | Deliverable | Exit evidence |
|---|---|---|
| 0 · Feasibility | Compile a minimal HWND with a Primitives state owner, one DirectWrite label, UI Automation action, DWM thumbnail and one COM callback. Include the independent guard handshake. | Clean AOT publish, zero staged DLLs, clean-machine launch, screen-reader action, balanced resource teardown. The metric probe covers only an earlier subset. |
| 1 · Safe desktop | F01–F03, F23, F27. Establish Reveal and recovery, session journal, accessible controls, appbars, key pass-through and minimal search. | Simulate process death before and after each mutation in a disposable Windows session. Verify emergency access independently of the main UI. Only then enable takeover for qualified builds. |
| 2 · Everyday shell | F04–F08, F21–F22 and core F24. Dock, real tray route, catalogue, launcher, switching, snap, settings and CLI. | Open desktop and packaged apps. Exercise multiple monitors, keyboard-only navigation, real tray items, search load and intact Windows routes. |
| 3 · Controls and tools | F09–F17 and remaining power actions. Devices, media, alerts, island, clipboard, capture and shelf. | Demonstrate permission denial, missing devices, corrupt entries, cancellation and native handoffs. Verify one notification dismissal cannot clear unrelated items. |
| 4 · Optional features | F18–F20 and remaining F24. Day, feeds, monitoring, usage integrations and automation. | Demonstrate network-off operation, time changes, bounded polling, protocol validation, integration removal and data deletion. |
| 5 · Qualification | F25–F28 across all stages. Packaging, update recovery, accessibility, native compatibility and performance. | Per-build Windows matrix, hardware results, benchmark records, signature verification, upgrade/rollback and uninstall proof. |

**Testing strategy.** Use TUnit and TUnit assertions only. Use the Mtpunittestmcp server for test coverage inspection. Model time and ordering with deterministic clocks and fake OS adapters. Verify state transitions, key pairing, focus restoration, geometry rounding, ranking, Unicode, stale result rejection, JSON migrations, feed expansion, per-item dismissal and journal replay. Use allocation probes outside assertion code. Test native bindings and crash recovery against isolated Windows accounts or VMs. Use CodexComputerRun for desktop interactions. Exercise actual device paths on hardware. Never run disruptive takeover tests against an active working desktop.

**Release blockers.** Any inaccessible stock feature, missing recovery path, unbounded resource growth, unexplained trimming or AOT warning, synthetic success on a failed system operation, or dependency on a redistributed DLL prevents qualification. Report gaps by feature ID, OS build and route. Private Explorer contracts, complete tray mirroring, consent-dependent Windows APIs, mixed-DPI rendering and assistive technology remain the highest-risk areas until validated.

**First implementation milestone.** Build a visible, keyboard-accessible bar that displays a reactive clock and an application list alongside Explorer. Demonstrate direct native rendering, observing a window change and releasing all resources. Prove the guard can restore a deliberately acquired test appbar before letting the product hide any Windows controls.
