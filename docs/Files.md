# Files and connected drives

[Everyday use](../README.md#everyday-use) · [Windows destinations](Windows-access.md#explorer-destinations) · [Measurements](Native-AOT-evidence.md#drive-search-and-folder-views)

## Open another window

With VeyloraRx running, use `VeyloraRxCtl files window` for a separate, resizable File Explorer. Repeat the command for another window. From the launcher’s **Files** panel, choose **Window** or press **Ctrl+N** to open its folder in a new window. Reopen the compact panel whenever you want to use it alongside the windows.

![VeyloraRx File Explorer with tabs, a folder list and a details pane](FileExplorer.png)

Each window has its own tabs, address history, search, selection, sort order, row density and visibility settings. The windows run on the VeyloraRx desktop thread. Closing one stops its folder worker and leaves the others open. Quitting VeyloraRx closes all of them.

| In a window | How to do it |
| --- | --- |
| Browse | Choose **Home** for the user profile, a place on the left, or **This PC** for connected drives. Press **Ctrl+L** to enter an absolute folder path. |
| Navigate | Use **Alt+Left**, **Alt+Right**, **Alt+Up** and **F5** for back, forward, parent and refresh. Each tab keeps up to 32 locations. |
| Use tabs and windows | **Ctrl+T** opens a tab, up to eight per window. **Ctrl+W** closes the current tab or the last tab’s window. **Ctrl+N** opens another window at the current location. |
| Search | **Ctrl+F** focuses search. Type in a folder to filter its names. Choose **Search all drives** or **This PC** and type a filename to search the shared index. |
| Change the list | Click a column name to sort. Click again to reverse. **View** changes row density, the eye shows hidden items and **Details** toggles the side pane when space permits. |
| Work with a selection | **Enter** opens the current item. Use **F2** to rename, **Ctrl+C** to copy a file, **Ctrl+X** to move and **Ctrl+V** to paste with the list focused. For **New folder** or **Rename**, type in the address field and press **Enter** or **Esc**. |
| Use a Windows feature | **Windows Explorer** opens the current folder in the system shell for its full context menu, sharing, permissions, Recycle Bin, cloud providers and other operations. |

## OneDrive and Work Folders

Open **This PC** or the compact drive picker to see every available local sync root. The first four also appear in the sidebar. VeyloraRx looks up the current Windows user's OneDrive account folders, synced library mounts and user environment settings. It checks that each local folder exists and lists it once, under its actual folder name. If two folders share a name, the extra entry includes its parent path. A PC without any available OneDrive roots has no OneDrive shortcuts. Work Folders is independent and uses its configured path or `%USERPROFILE%\Work Folders` when available.

Opening a file window or the compact panel, returning to **This PC**, and Windows environment and drive notifications trigger discovery on a background worker. If a provider links or unlinks a folder silently, press **F5** in any file window or choose **Refresh** in compact Files. The launcher and all windows share the updated list. You can always enter a local folder with **Ctrl+L**.

In a synced directory, the **Status** column shows a symbol next to each item. Select a row for a readable status in the details pane. Compact Files shows the symbol at the right of each row. This [live Status column](SyncStatus.png) shows both outlined and filled checks. The high-contrast theme uses the foreground colour for every state.

| Symbol | Meaning |
| --- | --- |
| Cloud | Online only. Opening or copying may cause the provider to download content. |
| Outlined check | Available on this device. |
| Filled check | Always available. |
| Clock or circular arrows | Sync pending or syncing. |
| Pause or cross | Sync paused or excluded. |
| Warning triangle or error badge | Attention required or sync failed. |
| Empty | No known provider state. |

The directory listing supplies file attributes. A worker requests fast Windows [transfer](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-sync_transfer_status) and [placeholder](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-placeholder_states) properties for visible rows. Transfer errors and pending work take precedence over availability. VeyloraRx avoids file icon extraction for entries marked offline or requiring recall. Each active sync view holds up to 256 status slots. Replacing the view discards queued work. Folder notifications refresh the view. If the provider changes its internal status without notifying Windows, use **F5**.

VeyloraRx uses the installed sync client. It does not sign in, change pinning, resolve conflicts or request file downloads during indexing. Use **Windows Explorer** for provider actions such as **Always keep on this device**, **Free up space** and sharing. Cloud items may be listed when you browse a folder even if a connected-drive search skips them.

## Browse in the compact launcher

Select **VeyloraRx File Explorer** or run `VeyloraRxCtl files` while VeyloraRx is running. The panel opens on the drive picker or your last location in this session. Enter a full directory path and press **Enter**, or select a drive and browse with the keyboard or mouse. **Up** moves to the parent. From a drive root it returns to the picker.

![Files in detailed view](Files.png)

| Task | How to do it |
| --- | --- |
| Find a file in this folder | Type part of its name. Clear the filter to show everything again. |
| Change the list | Choose **View**. Switch between details and compact rows, show hidden and system entries or sort by name, newest modification, largest size or file type. Folders come first. |
| Copy a file | Select the file and choose **Actions → Copy file**. Browse to another folder and choose **Actions → Paste here**. |
| Move a file or directory | Choose **Move to another folder** and then **Paste here** on the same volume. |
| Rename or create | Use **Rename** or **New folder**, enter one name and press **Enter**. |
| Open the Windows shell | Use **Actions → Open in Windows File Explorer**. This is also the route for copying directory trees, crossing volumes during a move, deleting, editing permissions and using shell extensions. |

The compact panel and every window share one pending copy or move selection and one active transfer. A second operation cannot replace an in-flight transfer. The Windows clipboard stays unchanged. The worker rejects existing destinations. A running copy accepts cancellation through **Actions**. A move or rename that Windows has already completed cannot be cancelled retroactively. Check VeyloraRx notifications for errors.

The folder worker watches the directory before reading it and reuses the snapshot for filter, density and sort changes. A single metadata pass retrieves names, sizes, directory flags and timestamps. Only visible rows need display strings, and the last 32 row slots are cached. Compact rows skip size and date formatting. Icon requests use the shell and application icon cache. The list keeps the first 100,000 visible entries in enumeration order before sorting. **Partial list** indicates more entries exist. Open Windows File Explorer to browse the rest.

## Search connected drives

Type `/invoice` in the launcher or compact Files panel, type `invoice` in a window at **This PC**, or use `VeyloraRxCtl search /invoice`. The first files-only search in a session starts a worker for ready fixed, removable and mapped drives. Ordinary launcher startup and opening the browser do not start that scan. A first scan takes time and may contact mapped network storage. Cached filenames can appear before the scan completes. Select the index status row to open Files.

VeyloraRx searches names without reading file contents. The windows and compact panel combine live changes and drive matches. Launcher search also includes the local launcher inventory. Each query returns up to 60 distinct targets. The drive scan skips inaccessible directories and hidden, system, offline and recall-on-access entries. Reparse points are skipped unless Windows identifies a fully available [cloud placeholder](https://learn.microsoft.com/en-us/windows/win32/api/cfapi/nf-cfapi-cfgetplaceholderstatefromattributetag). The browser's visibility option applies to that folder view only. The scan has a 48 MiB packed page budget divided across ready drives. This does not cap total process memory. The active snapshot, a replacement under construction, database serialization and the separate launcher index can coexist. **Partial index** can indicate a budget limit, watcher failure or cache error. A completed scan cannot guarantee access to every file.

**Actions → Refresh** reloads a folder. The file browser separately watches folder names, timestamps, size and attribute changes. A disconnected or inaccessible location offers **Return to drives**.

Drive search watches file and directory names and visibility attributes. Moving a folder retires the old paths together. The worker walks only the incoming subtree and ignores results that a newer change has replaced. A hidden parent or an ordinary link blocks traversal. Duplicate paths and stale descendants no longer use up the 60 available places. Use **Refresh apps and files** to repair missed changes or refresh a reconnected drive.

## Cache and privacy

ReactiveDB 0.1.0-alpha.1 stores packed filename and directory metadata under `%LOCALAPPDATA%\VeyloraRx\Search`. All Explorer windows, the compact panel and launcher search share one `Files.dbrx` database. A single worker opens it once per refresh, with one key per root and volume serial. Earlier per-drive databases are ignored and left intact. Opening another window creates no extra database or recursive drive scan. A missing or zero serial keeps that drive in memory only. These identifiers help distinguish reused letters but are not unique credentials. Files may be stale after a drive or network mapping changes.

The cache is local, unencrypted and retained across restarts and disconnections. It contains paths that can reveal sensitive names. To clear it, quit VeyloraRx, check that Windows controls are available and remove the cache files and their sidecars from this Search directory only. The next files-only query rebuilds the cache. Leave the rest of the VeyloraRx data directory intact. An unreadable cache is preserved and the worker tries a fresh in-memory scan.

## Threading and recovery

- The index worker watches roots, validates cached page boundaries and canonical paths, scans metadata and replaces a changed root in a single database transaction. A dirty database is checkpointed at disposal. An unchanged generation skips the write.
- ReactiveDB supplies a keyed root snapshot. The ranking worker queries published packed pages directly. It checks a small three-character filter before exact case-insensitive matching and creates full paths for hits. The host uses 2,048 names per page. Short and non-ASCII queries bypass the filter.
- The recursive watcher coalesces bursts for 75 ms and takes up to 128 queued changes per batch. A directory change may enumerate additional files with cancellation. It retains up to 8,192 paths or 8 MiB of UTF-16 path data. Overflow invalidates the snapshot for search and requests one repair scan. Recent changes are held in memory until a scan persists a complete replacement.
- Published index changes refresh all active drive searches. A normal folder uses a separate directory watch for current metadata and can be opened with the database offline. The folder and ranking workers process the latest request. Results travel through the Win32 message queue. The window thread checks the request generation before replacing rows. An edit cannot launch a stale file while the new result set is pending. The UI can accept another request while an operating system call finishes.
- File operations run on a worker. Completion invalidates the active directory and errors are posted to the shell. Closing Files cancels its directory watch. A shell exit requests cancellation. Recovery of the Windows taskbar and Explorer is independent of cache availability.
