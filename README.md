<picture>
  <source media="(prefers-color-scheme: dark)" srcset="branding/hero-dark.svg">
  <img src="branding/hero-light.svg" width="100%" alt="VeyloraRx — A native desktop shell for Windows">
</picture>

# VeyloraRx

VeyloraRx puts a launcher, task switcher, dock and system controls on the Windows desktop. It runs alongside Explorer and can temporarily hide the Windows taskbar. The Win32 launcher pairs a native search field with keyboard navigation and a preview of the selected action. `ReactiveUI.Primitives` signals keep the selected page, query and result in sync.

**Preview for Windows 11 x64.** Start with `VeyloraRx.exe --safe` to keep the Windows taskbar visible. Guarded takeover is the default on a normal launch. A second `--safe` launch asks the running shell to reveal Windows. Crash recovery, multi-monitor layouts and native feature access still need [isolated Windows qualification](docs/Recovery-qualification.md).

**Upgrading from an earlier preview** — Quit the previous shell and check that the Windows taskbar is visible before starting VeyloraRx. The renamed app uses a separate profile, search cache and recovery journal. It leaves earlier data in place.

## Getting back to Windows

- Select **Show Windows controls** in the top bar. During guarded takeover, **Ctrl+Shift+F11** also requests recovery from a separate process. Windows controls remain available until you choose **Resume VeyloraRx**.
- Open Event Viewer with `VeyloraRxCtl tool event-viewer` or browse [Windows tools](docs/Windows-access.md#administration-and-diagnostics) with `VeyloraRxCtl access native:`.
- Use `VeyloraRxCtl settings-page taskbar` to open [Windows taskbar settings](docs/Windows-access.md#direct-settings-pages). Use `VeyloraRxCtl settings` for VeyloraRx preferences.
- Open **Windows shortcuts and settings** in the launcher, or run `VeyloraRxCtl access`. Search for Start, Run, Task View, [accessibility](docs/Accessibility-actions.png) or **Windows notification area**. You can also type a shortcut such as `Win+Space` to preview its action. Try `Win+T` for the native taskbar, `Win+Ctrl+V` for sound output or `Win+2` to open or switch to the second [pinned Windows taskbar app](docs/Windows-access.md#native-taskbar-and-quick-actions). The 305 actions include [Show Desktop, minimize, restore and Windows File Explorer](docs/Windows-access.md#native-taskbar-and-quick-actions), [advanced display, audio device, app privacy and update settings](docs/Windows-access.md#direct-settings-pages), Explorer folders, [16 Control Panel items](docs/Windows-access.md#control-panel-items), [Narrator, Magnifier, live captions and language switching](docs/Windows-access.md#accessibility-and-input), contrast themes, storage recommendations and [administration tools](docs/Windows-access.md#administration-and-diagnostics) such as Event Viewer and Device Manager. Windows-key actions reveal Explorer first. Volume and media keys leave the dock in place.
- Use **Show Windows controls** for the original tray overflow, notification actions, jump lists and other Windows features. Windows decides which controls are available on this device.
- Select **Quit** from the recovery window, or search for **Quit VeyloraRx**.
- If VeyloraRx stops responding, use Task Manager’s **Run new task** to run `VeyloraRx.exe --restore` from its installation directory. If Explorer is absent, run `explorer.exe` from the Windows directory.

VeyloraRx leaves the Windows sign-in shell unchanged. The separate guard must acknowledge a snapshot of visible Explorer taskbars and register the recovery shortcut before takeover. Before hiding each taskbar, VeyloraRx records the original state, process identity and pending change in a per-session journal. [Two checksummed records](docs/Recovery-qualification.md#damaged-journal-after-both-peers-exit) allow recovery from one damaged copy after both processes exit. The guard monitors the host and checks UI responsiveness. If an emergency restore leaves a taskbar hidden, the guard can [retry independently](docs/Recovery-qualification.md#emergency-recovery-without-ui-acknowledgement) even when the desktop accepts a message but never processes it. If the guard exits, a worker can restore taskbar visibility even when the UI is blocked. The `--restore` command can signal the guard directly if the desktop window stops responding. A second `--safe` launch or `--restore` can interrupt startup before the first window appears. VeyloraRx attempts recovery before opening personal data. If replay fails or the health timer cannot start, takeover stays disabled. If Explorer is missing, recovery can start the Windows shell. Recovery is best effort. Killing both processes together or blocking Explorer can still require manual repair.

<p>
  <img src="docs/Launcher.png" width="49%" alt="VeyloraRx launcher with Windows controls selected">
  <img src="docs/Layouts.png" width="49%" alt="Layout panel with a grid preview and display preferences">
</p>

## Choose a desktop style

Open **Settings → Appearance and themes** or type `#` in the launcher. Click a preset or use the arrow keys and press **Enter**. A checkmark identifies the saved choice. You can also type `# plasma`, `# macOS` or `# Windows 11` to narrow the list.

Choose **Automatic**, **Light** or **Dark** for each style. Automatic follows the Windows app colour preference. The original VeyloraRx presets are still available. The choice applies to VeyloraRx on all displays and leaves the Windows theme and wallpaper alone.

<a href="docs/Appearance.md">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/ThemeGalleryDark.png">
    <img src="docs/ThemeGalleryLight.png" alt="VeyloraRx theme gallery with Windows, macOS, Plasma and original choices">
  </picture>
</a>

[Compare the presets and see the theme commands](docs/Appearance.md). The Windows 11 style starts centred. Choose **Windows taskbar alignment** in VeyloraRx Settings to move the group to the left. [Desktop research and motion](docs/Desktop-themes.md) covers the four layouts and how Windows accessibility preferences affect animation.

## Displays, desktops and layouts

Type `@` in the launcher to list open windows. On wider panels, the selected window has a [live preview](docs/WindowPreview.png) when VeyloraRx can verify its identity and current desktop. The application icon is the fallback. Select a window with the arrow keys and press **Ctrl+S** or click **Snap**. Choose a half, quarter, third or the whole work area and press **Enter**. The [Snap preview](docs/Snap.png) shows the zone for the selected window’s monitor. Use **Layout → Undo last arrangement** to put it back. Windows Snap remains available with **Win+Z**.

When results extend beyond the panel, use the page arrows above the list, the mouse wheel or **Page Up** and **Page Down**.

Select **Layout** at the top of the launcher. Window arrangements apply to the monitor where you opened the panel. **Undo last arrangement** restores positions from the most recent successful arrangement in this session. VeyloraRx skips windows whose process lifetime, thread or original placement it cannot verify. A window reported closed or recreated loses its Undo entry. Use **Win+Z** for Windows Snap.

| Control | What changes |
| --- | --- |
| Grid, Columns or Rows | Arrange visible, non-minimized windows on the current desktop and display |
| Compact, Balanced or Spacious | Adjust the height of bars and rows, the launcher size and dock spacing |
| All | Place a bar and dock on each monitor and group running windows by display |
| Primary | Keep the controls on the primary monitor |
| Active | Move the controls to the foreground window’s monitor |

Enable **Auto-hide dock** in Settings to keep a thin pointer target at the edge of each selected display. Moving onto the edge expands the dock. It collapses on the next status tick after the pointer leaves. Auto-hide releases the dock’s work-area reservation. **More +N** opens the window picker when a dock runs out of space.

Use **Task View** to manage Windows desktops. Search for **New virtual desktop**, **Previous desktop** or **Next desktop** to use Windows desktop shortcuts. **Show Windows controls** keeps the original Windows shell within reach.

The dock shows your pinned apps first, even when they’re closed. Select a pin to launch it. A running app with several windows on one display gets a count. Select the group to choose a window. Pins to executables and packaged apps join their matching windows. A local shortcut can join a running app when it names an executable without arguments. Other shortcuts stay separate. Launching a closed app always uses the original pin.

VeyloraRx uses icons supplied by running applications, installed packages and local shortcuts wherever possible. While an icon loads or when the source is unavailable, the launcher keeps a built-in symbol visible. Search for **Snipping Tool** to open the app or choose **Capture with Snipping Tool** to start a capture.

<p>
  <img src="docs/Packaged.png" width="49%" alt="Snipping Tool app and capture command with their registered Windows icon">
  <img src="docs/Application.png" width="49%" alt="File Explorer with its own icon in the result and preview">
</p>

The client also accepts `VeyloraRxCtl layout Compact` and `VeyloraRxCtl displays Active`. Omit the value to read the current preference.

## Everyday use

Press **Ctrl+Alt+Space** or click **VeyloraRx Search**. Type a query, use the arrow keys, then press **Enter** or double-click a result. **Esc** clears the query, then closes the panel. Type **?** for help.

| Input | Action |
| --- | --- |
| `> settings` | Find a shell command |
| `@ title` | Switch to an open window |
| `/ report` | Search filenames on connected drives and in your indexed folders |
| `, bluetooth` | Open a Windows control |
| `= (6+2)*5` | Calculate and copy the result on Enter |
| `#` or `# dark` | Browse all themes or filter by name |
| `; text` | Search opt-in clipboard history |
| `+ Call Sam tomorrow 14:00` | Schedule an appointment |
| `+ Team review tomorrow all-day weekly` | Add a recurring all-day task |
| `+ Design review tomorrow 09:00 weekly tz:Eastern Standard Time` | Keep a meeting at 09:00 in its own time zone |
| `+ Water plants daily` | Repeat a task when completed |
| `timer 15 Break` | Start a countdown |

**Ctrl+P** toggles a pin on a launcher result. In **Pinned apps** use the up and down buttons or **Ctrl+Up** and **Ctrl+Down** to reorder the selected entry. On a window result, **Ctrl+G** filters to that application and **Esc** leaves the group. **Ctrl+Left**, **Ctrl+Right** and **Ctrl+Up** place or maximize the window. **Delete** with the result list focused removes a shelf reference or pin. A shelf reference never deletes its target. For plans and open windows, **Delete** shows a confirmation. Press **Enter** or select the confirmation button within 15 seconds. **Esc** cancels. Changing the selection or session cancels the request.

Search keeps the last complete index available while updating folders. It watches the Start Menu, Desktop, Documents and Downloads folders and refreshes changed roots in the background. VeyloraRx reads packaged applications at startup and listens for changes in the Windows Apps folder. If an app is missing or a folder reconnects, choose **Refresh apps and files** to rebuild the list.

Run `VeyloraRxCtl performance` to open **Performance and battery**. The panel shows up to 30 CPU and memory samples and the latest power status. Sampling pauses while no status surface is visible.

### Calendar and appointment picker

Open **Calendar** from the clock or run `VeyloraRxCtl calendar`. Select **Today** or enter a date such as `2028-02-29`. Use the arrow keys and Enter, or double-click, to move by day or month. Month changes use the last available day if the destination month is shorter. The date heading opens Windows date and time settings. **Show all plans** clears the date filter.

The agenda lists appointments on their displayed dates, including completed appointments. It shows the current occurrence of a repeating series. Completing an occurrence advances the series. Timers and undated tasks remain in the full list.

Type `+ Design review tomorrow 09:00 weekly` in Search, Plans or Calendar and select **Choose time zone**. Type part of an installed zone ID or a city shown in its Windows display name. Select a result to fill in the draft, then review it and choose **Add** to save. **Use local time** removes the zone suffix.

### Appointment time zones

Append `tz:` and a Windows time zone ID after the date, time and optional repeat interval. For example, `+ Release 2027-03-12 15:00 tz:UTC` uses UTC. Run `tzutil /l` to list the IDs available on this computer. The calendar heading shows the local date. Each zoned row shows its own date, time and zone. “Tomorrow” uses the selected zone’s calendar. Omit the suffix to use local time.

If the clocks move forward and skip a time, VeyloraRx rejects a new appointment at that time. An existing series skips that occurrence and returns to its usual time on the next valid date. When the clocks move back and a time occurs twice, VeyloraRx uses the later instant. If Windows no longer recognizes a saved zone, the series stays pending until the zone is available again.

If a plan change cannot be saved, VeyloraRx keeps the previous plan. An expired timer stays pending until the save succeeds. VeyloraRx reports the failure and retries after 30 seconds.

<p>
  <img src="docs/Windows.png" width="49%" alt="Windows access with shortcuts for Start, Run, Quick Settings, the tray and Task View">
  <img src="docs/Performance.png" width="49%" alt="Performance with CPU and memory charts and battery status">
</p>

Opt-in [clipboard history](docs/Clipboard-privacy.md) keeps eligible text in memory and skips file selections, producer exclusions and the shell’s own clipboard writes. Capture requires Windows session monitoring and an unlocked session. Session changes clear the history, current query and displayed results. Locking during takeover releases Windows controls. Use **Resume VeyloraRx** after unlocking.

If settings cannot be loaded, VeyloraRx tries the backup, then defaults, with takeover disabled. [Settings recovery](docs/Settings-writers.md) keeps the validated backup and saves a displaced primary separately during explicit repair. If another window is saving, retry when it finishes. When the file changes externally, a local edit offers cancellation, reload or an explicit overwrite. A damaged plans file is preserved in a separate recovery copy. An unreadable shelf is protected against writes.

Preferences live in `%APPDATA%\VeyloraRx\settings.json`. Plans and shelf references live under `%LOCALAPPDATA%\VeyloraRx`.

## Browse and search files

Run `VeyloraRxCtl files window` for a resizable **VeyloraRx File Explorer**. Press **Ctrl+N** to open another window at the same folder or **Ctrl+T** for a tab. Select folders and press **Ctrl+Enter** for separate tabs or **Shift+Enter** for a new window. Use **Ctrl+L** to enter a folder, **Ctrl+F** to search and the column headers to sort. Choose **ZIP** to [compress selected files and folders](docs/Files.md#zip-archives), or use **Actions → Compress to ZIP…** in compact Files. Choose **Windows Explorer** for the full Windows shell menu and file operations.

![VeyloraRx File Explorer showing application icons, tabs and selection details](docs/FileExplorer.png)

For the [compact Files panel](docs/Files.png), choose **VeyloraRx File Explorer** in the launcher or run `VeyloraRxCtl files`. **Window** opens its current folder separately. Both the panel and standalone windows support selecting multiple files and ordinary folders together. Choose **Invert** or press **Ctrl+I** with the list focused to swap selected and unselected rows in the current results. Use **Ctrl+C** or **Ctrl+X** with the list focused, then **Ctrl+V** in the destination folder.

VeyloraRx lists available OneDrive accounts and synced libraries by their local folder names in **This PC** and the compact drive picker. Work Folders appears separately when available. Press **F5** after an account change to refresh all open views. [Status icons](docs/Files.md#onedrive-and-work-folders) show availability, pending transfers and provider errors in both views.

Try `ext:txt content:"project plan"` in a folder or at **This PC**. In the launcher, use `/ext:txt content:"project plan"`. [File search operators](docs/Files.md#search-metadata-and-text) also filter by name, path, size and modification time. Text is read on demand and stays out of the database.

For a wider search, type `/invoice` in the launcher or compact panel, search **This PC** in any Explorer window, or run `VeyloraRxCtl search /invoice`. The first file search starts a background scan of ready fixed, removable and mapped drives. All windows share one active ReactiveDB cache, normally `Files.dbrx`. A background worker updates active searches as files change. A directory move removes the old results and queues the incoming tree for a background scan. The cache retains filenames and directory paths under `%LOCALAPPDATA%\VeyloraRx\Search`, including entries from disconnected drives.

If ReactiveDB rejects the cache data, VeyloraRx preserves the original files and [rebuilds the index](docs/Files.md#recovery-and-reopen-costs) in `Files.recovered.dbrx`. A locked database or an unreadable replacement leaves search running in memory.

Use **Settings → Save drive cache on disk** to switch to memory-only drive indexing. Existing cache files remain on disk. Type `>rebuild drive cache` in the launcher to rescan connected drives.

See [Files and connected drives](docs/Files.md) for privacy, limits and recovery, and the [Native AOT measurements](docs/Native-AOT-evidence.md#drive-search-and-folder-views) for query and folder timings.

## Build and verify

Use the .NET 11 SDK and Windows Native AOT build tools, including MSVC x64 and the Windows SDK. Run from the repository root.

```text
dotnet build VeyloraRx.slnx -c Release
dotnet run tools/Verify.cs -- --publish-only
dotnet run tools/Verify.cs -- --coverage-only
```

For co-development, point `VeyloraRxReactiveDBProject` at a trusted local `ReactiveDB.csproj`. You can set it in the environment for one build. To use a sibling checkout on this computer, create the following untracked `VeyloraRx.ReactiveDB.props.user` at the repository root. The environment setting takes precedence.

```xml
<Project>
  <PropertyGroup>
    <VeyloraRxReactiveDBProject>$(MSBuildThisFileDirectory)..\ReactiveDB\src\ReactiveDB\ReactiveDB.csproj</VeyloraRxReactiveDBProject>
  </PropertyGroup>
</Project>
```

With neither setting, MSBuild restores ReactiveDB `0.1.0-alpha.2` from NuGet. See the [package verification notes](docs/Verification.md#reactivedb-010-alpha2) for the release checks and the separate history of the earlier alpha.1 detection.

The publish check writes separate `VeyloraRx.exe` and `VeyloraRxCtl.exe` outputs under `artifacts/publish` and rejects sidecar DLLs. The test check uses TUnit and Microsoft Testing Platform, writes Cobertura reports under `artifacts/coverage` and fails on incomplete coverage. The [verified Release run](docs/Verification.md) passed 1,488 tests with 100% line and branch coverage of VeyloraRx production sources, including automatic properties. The raw reports also include the locally built ReactiveDB dependency.

### Portable ZIP

Successful **Windows verification** pull request runs retain the unsigned `VeyloraRx-win-x64.zip` for seven days. Review the proposed merge and follow the [isolated alpha test and recovery guide](docs/Alpha-Testing.md) before running it. The ZIP contains both Native AOT executables, documentation and branding.

Pass the two output folders printed by the publish check to [Package.cs](tools/Package.cs), desktop first. Replace the example folder names with the actual paths.

```text
dotnet run tools/Package.cs -- "artifacts/publish/VeyloraRx/desktop-build-id" "artifacts/publish/VeyloraRxCtl/client-build-id"
```

The command verifies the two native x64 executable headers, rejects DLLs and checks every archive entry against its input before replacing `artifacts/VeyloraRx-win-x64.zip`. It prints a SHA-256 digest for comparison. The preview is unsigned. Extract it into its own folder. Before switching versions, quit VeyloraRx and confirm that Windows controls are visible. Run the new copy with `--safe` first.

The optional command client talks to a running VeyloraRx session over a local named pipe. Try `VeyloraRxCtl status --json`, `VeyloraRxCtl search calculator`, `VeyloraRxCtl access privacy`, `VeyloraRxCtl layouts`, `VeyloraRxCtl reveal`, `VeyloraRxCtl resume` or `VeyloraRxCtl help`. The search and run commands open the launcher for user selection. Use `VeyloraRxCtl pins` to see pinned apps and `VeyloraRxCtl plans` to review plans without creating one.

If a command reports `handler_failed`, its outcome is uncertain. Check the current state before retrying. VeyloraRx keeps listening for other commands and does not automatically repeat the failed request.

Run `VeyloraRxCtl destinations` to [find Windows commands offline](docs/Windows-access.md#find-a-windows-command). Try `VeyloraRxCtl destinations display` or `VeyloraRxCtl destinations panel folder --json`. Listing commands leaves the desktop unchanged.

Type `? snap` or `? duplicate tab` in Search to [find VeyloraRx shortcuts](docs/Windows-access.md#find-veylorarx-shortcuts). With the shell running, try `VeyloraRxCtl keys Ctrl+Up` to see how a key changes with the selected view.

Run `VeyloraRxCtl shortcuts Ctrl+Shift+Esc` to find a Windows shortcut offline. Use `VeyloraRxCtl access id:task-manager` to [preview one action](docs/Windows-access.md#find-and-preview-a-keyboard-action) and choose whether to activate it.

Use `VeyloraRxCtl access shell:` to browse 20 [Explorer destinations](docs/Windows-access.md#explorer-destinations) or `VeyloraRxCtl folder downloads` to open Downloads directly. `folder` accepts a registered ID only. A `handed_off` response means Windows accepted the request or VeyloraRx queued shutdown.

## Project guides

[Verification results](docs/Verification.md) · [Design](DESIGN.md) · [Feature inventory](docs/Feature-inventory.md) · [Windows access](docs/Windows-access.md) · [Remaining work](docs/Backlog.md) · [Brand assets](branding/README.md) · [License](LICENSE)
