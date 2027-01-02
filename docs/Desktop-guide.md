# Desktop shortcuts and commands

[Quick start](../README.md#get-the-preview) · [File Explorer](Files.md) · [Windows controls](Windows-access.md)

## Keyboard and dock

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

## Window groups and layouts

Type `@` in the launcher to list open windows. On wider panels, the selected window has a [live preview](WindowPreview.png) when VeyloraRx can verify its identity and current desktop. The application icon is the fallback. Select a window with the arrow keys and press **Ctrl+S** or click **Snap**. Choose a half, quarter, third or the whole work area and press **Enter**. The [Snap preview](Snap.png) shows the zone for the selected window’s monitor. Use **Layout → Undo last arrangement** to put it back. Windows Snap remains available with **Win+Z**.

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

In **Windows**, use **Close view** to dismiss the switcher while keeping the selected application open. Live previews stay in place as a transfer updates its progress in the window title.

Right-click a running app on the dock and choose **Close window**. For a group, choose a window by title or select **Close all windows** to close the group on that dock. Apps can ask you to save changes or decline the request. A pin with no running window has no close command.

The dock shows your pinned apps first, even when they’re closed. Select a pin to launch it. A running app with several windows on one display gets a count. Select the group to choose a window. Pins to executables and packaged apps join their matching windows. A local shortcut can join a running app when it names an executable without arguments. Other shortcuts stay separate. Launching a closed app always uses the original pin.

VeyloraRx uses icons supplied by running applications, installed packages and local shortcuts wherever possible. While an icon loads or when the source is unavailable, the launcher keeps a built-in symbol visible. Search for **Snipping Tool** to open the app or choose **Capture with Snipping Tool** to start a capture.

<p>
  <img src="Packaged.png" width="49%" alt="Snipping Tool app and capture command with their registered Windows icon">
  <img src="Application.png" width="49%" alt="File Explorer with its own icon in the result and preview">
</p>

The command-line client also accepts `VeyloraRxCtl layout Compact` and `VeyloraRxCtl displays Active`. Omit the value to read the current preference.

## Calendar and appointment picker

Open **Calendar** from the clock or run `VeyloraRxCtl calendar`. Select **Today** or enter a date such as `2028-02-29`. Use the arrow keys and Enter, or double-click, to move by day or month. Month changes use the last available day if the destination month is shorter. The date heading opens Windows date and time settings. **Show all plans** clears the date filter.

The agenda lists appointments on their displayed dates, including completed appointments. It shows the current occurrence of a repeating series. Completing an occurrence advances the series. Timers and undated tasks remain in the full list.

Type `+ Design review tomorrow 09:00 weekly` in Search, Plans or Calendar and select **Choose time zone**. Type part of an installed zone ID or a city shown in its Windows display name. Select a result to fill in the draft, then review it and choose **Add** to save. **Use local time** removes the zone suffix.

### Appointment time zones

Append `tz:` and a Windows time zone ID after the date, time and optional repeat interval. For example, `+ Release 2027-03-12 15:00 tz:UTC` uses UTC. Run `tzutil /l` to list the IDs available on this computer. The calendar heading shows the local date. Each zoned row shows its own date, time and zone. “Tomorrow” uses the selected zone’s calendar. Omit the suffix to use local time.

If the clocks move forward and skip a time, VeyloraRx rejects a new appointment at that time. An existing series skips that occurrence and returns to its usual time on the next valid date. When the clocks move back and a time occurs twice, VeyloraRx uses the later instant. If Windows no longer recognizes a saved zone, the series stays pending until the zone is available again.

If a plan change cannot be saved, VeyloraRx keeps the previous plan. An expired timer stays pending until the save succeeds. VeyloraRx reports the failure and retries after 30 seconds.

## Command line

Open Command Prompt in the extracted folder. Run `VeyloraRxCtl.exe files window` for a separate file browser or `VeyloraRxCtl.exe files` for the compact panel.

The optional command client talks to a running VeyloraRx session over a local named pipe. Try `VeyloraRxCtl status --json`, `VeyloraRxCtl search calculator`, `VeyloraRxCtl access privacy`, `VeyloraRxCtl layouts`, `VeyloraRxCtl reveal`, `VeyloraRxCtl resume` or `VeyloraRxCtl help`. The search and run commands open the launcher for user selection. Use `VeyloraRxCtl pins` to see pinned apps and `VeyloraRxCtl plans` to review plans without creating one.

If a command reports `handler_failed`, its outcome is uncertain. Check the current state before retrying. VeyloraRx keeps listening for other commands and does not automatically repeat the failed request.

Run `VeyloraRxCtl destinations` to [find Windows commands offline](Windows-access.md#find-a-windows-command). Try `VeyloraRxCtl destinations display` or `VeyloraRxCtl destinations panel folder --json`. Listing commands leaves the desktop unchanged.

Type `? snap` or `? duplicate tab` in Search to [find VeyloraRx shortcuts](Windows-access.md#find-veylorarx-shortcuts). With the shell running, try `VeyloraRxCtl keys Ctrl+Up` to see how a key changes with the selected view.

Run `VeyloraRxCtl shortcuts Ctrl+Shift+Esc` to find a Windows shortcut offline. Use `VeyloraRxCtl access id:task-manager` to [preview one action](Windows-access.md#find-and-preview-a-keyboard-action) and choose whether to activate it.

Use `VeyloraRxCtl access shell:` to browse 20 [Explorer destinations](Windows-access.md#explorer-destinations) or `VeyloraRxCtl folder downloads` to open Downloads directly. `folder` accepts a registered ID only. A `handed_off` response means Windows accepted the request or VeyloraRx queued shutdown.

## Local data and recovery

If settings cannot be loaded, VeyloraRx tries the backup, then defaults, with takeover disabled. [Settings recovery](Settings-writers.md) keeps the validated backup and saves a displaced primary separately during explicit repair. If another window is saving, retry when it finishes. When the file changes externally, a local edit offers cancellation, reload or an explicit overwrite. A damaged plans file is preserved in a separate recovery copy. An unreadable shelf is protected against writes.

Preferences live in `%APPDATA%\VeyloraRx\settings.json`. Plans and shelf references live under `%LOCALAPPDATA%\VeyloraRx`.

If ReactiveDB rejects the cache data, VeyloraRx preserves the original files and [rebuilds the index](Files.md#recovery-and-reopen-costs) in `Files.recovered.dbrx`. A locked database or an unreadable replacement leaves search running in memory.

Use **Settings → Save drive cache on disk** to switch to memory-only drive indexing. Existing cache files remain on disk. Type `>rebuild drive cache` in the launcher to rescan connected drives.

See [Getting back to Windows](../README.md#getting-back-to-windows) for emergency steps and [recovery qualification](Recovery-qualification.md) for guard behaviour.
