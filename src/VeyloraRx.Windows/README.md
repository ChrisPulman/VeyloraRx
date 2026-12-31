# Windows task services

`WindowCatalog` supplies a fresh task snapshot in native Z order. Call `GetWindows()` when the host refreshes its view; no background thread or subscription is retained. All windows in the current process are omitted, alongside the desktop shell, invisible windows, cloaked windows, transient owned/tool windows and empty captions. An explicit taskbar application style overrides the owned/tool filter.

`WindowItem.Handle` is an opaque numeric identity. Commands recheck its process ID before requesting an action. Re-enumerate after actions; Windows can deny foreground activation, a target can exit, and handles can be reused. Titles are capped at 4095 characters. Process image and packaged application identity are optional when process access is denied; the executable path supplies the identity fallback.

`Activate` restores an iconic task and requests foreground activation. `Toggle` minimizes the current foreground task or activates another. `Close` posts `WM_CLOSE`, preserving the target application's save prompts and cancellation. `Snap` places a window in its nearest monitor work area; odd widths leave the extra pixel on the right. `ShowDesktop` requests minimization for eligible tasks and reports failure if any target is stale or rejects its request. It does not retain a restore group.

`WindowLayouts.Snap` captures the selected window directly. It requires a verified thread, process lifetime, current desktop and valid work area. `WindowLayoutGeometry.TrySnap` supplies the same zone proportions to the preview and the placement code. A successful placement retains the previous placement for one undo. Native Snap groups and suggestions remain available through Windows.

A successful action means Windows accepted the request. The application can still adjust its bounds. Minimize, restore and close use asynchronous system requests. Successful real-window activation, close prompts, display scaling and multi-monitor positioning still require qualification in an isolated Windows session. Unit tests simulate these operations. Native forwarding failure tests use only a negative, nonbroadcast, nonpseudo handle after verifying it does not identify a live window. Read-only discovery and monitor queries also run against Windows.

All runtime imports use source-generated `LibraryImport`, restricted to the system directory. No runtime packages or helper DLLs are required. The internal call boundary permits deterministic tests without changing desktop state.

## Workspace management

`VirtualDesktops` checks membership with the documented Windows virtual desktop manager. VeyloraRx moves its own shell surfaces and hands desktop creation, navigation and overview to Windows shortcuts. The manager remains on its owning thread.

`WindowLayouts.Arrange(kind, anchor)` selects the launcher's display, captures placements for eligible windows and requests a grid, rows or columns. The work area excludes reserved edges. `Undo()` rechecks each target against the recorded window and process ID, then requests restoration of the last successful arrangement. Windows may enforce application-specific minimum sizes. The tests use an isolated user interface thread and a test-owned window for native placement.

The window switcher requires positive current-desktop membership before displaying a live preview. A single DWM thumbnail follows the selection on the detail card. Closing the panel releases the registration. If identity, desktop membership or composition is unavailable, the application icon remains available.

The dock uses bounded shortcut metadata on the icon worker. A local executable target without arguments can match a running image. Remote, ambiguous and parameterized shortcuts keep their separate pins. Grouping never changes the shortcut used for launch.

## Validation

```text
dotnet build src/VeyloraRx.Windows -c Release
dotnet run --project tests/VeyloraRx.Windows.Tests -- --coverage --coverage-settings tools/Coverage.config --coverage-output-format cobertura
```

The coverage report is inspected with Mtpunittestmcp. Passing coverage establishes exercised source paths; it does not qualify Windows behavior on hardware.
