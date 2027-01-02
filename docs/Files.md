# Files and connected drives

[Everyday use](../README.md#everyday-use) · [Windows destinations](Windows-access.md#explorer-destinations) · [Measurements](Native-AOT-evidence.md#drive-search-and-folder-views)

Hover over an Explorer toolbar or navigation button to see its current name. You can keep a right-click menu open while the folder refreshes. VeyloraRx checks that the same files or folders are still selected before running your command.

## Open another window

Press **Ctrl+Alt+E** or select **File Explorer** in the wide launcher header. You can also type **File Explorer** and press **Enter**. The first result opens a VeyloraRx window. **Win+E** and **Windows File Explorer** open the Windows browser. If another application owns the shortcut, use the launcher.

With VeyloraRx running, use `VeyloraRxCtl files window` for a separate, resizable File Explorer. Repeat the command for another window. From the launcher’s **Files** panel, choose **Window** or press **Ctrl+N** to open its folder in a new window. Reopen the compact panel whenever you want to use it alongside the windows.

![VeyloraRx File Explorer with tabs, a folder list and a details pane](FileExplorer.png)

Each window has its own tabs, address history, search, selection, sort order, row density and visibility settings. The windows run on the VeyloraRx desktop thread. Closing one stops its folder worker and leaves the others open. Quitting VeyloraRx closes all of them.

| In a window | How to do it |
| --- | --- |
| Browse | Choose **Home** for the user profile, a place on the left, or **This PC** for connected drives. Press **Ctrl+L** or **Alt+D** to enter an absolute folder path. |
| Navigate | Use **Alt+Left**, **Alt+Right**, **Alt+Up** and **F5** for back, forward, parent and refresh. When moving to a parent folder, VeyloraRx selects the folder you just left if it is still available. **Ctrl+R** also refreshes the current location. Each tab keeps up to 32 locations. In compact Files, focus the list and press **Alt+Up** to go to the parent folder. |
| Use tabs and windows | **Ctrl+T** opens a tab, up to eight per window. **Ctrl+W** closes the current tab or the last tab’s window. **Duplicate** or **Ctrl+N** opens another window at the current location. |
| Manage tabs | Right-click the file list and open **Tabs** to create, duplicate, reopen, switch or close tabs. **Close tab** is disabled when only one tab remains. |
| Reorder tabs | Press **Ctrl+Shift+Page Up** to move the current tab left or **Ctrl+Shift+Page Down** to move it right. The tab stops at either end. Its folder, search and selected files stay in place. |
| Close a group | Right-click the file list and choose **Tabs → Close tabs to the right** or **Close other tabs**. Press **Ctrl+Shift+T** repeatedly to reopen the closed tabs in order. |
| Duplicate a tab | **Ctrl+Shift+K** copies the current query and navigation history into an adjacent tab. Editing either query leaves the other intact. |
| Switch tabs | **Ctrl+Tab** moves right and **Ctrl+Shift+Tab** moves left. Both wrap around. **Ctrl+1** through **Ctrl+8** select an open tab by position. **Ctrl+9** selects the last tab. |
| Reopen a tab | **Ctrl+Shift+T** restores the most recently closed tab in its original position with its back and forward history. Each window remembers up to seven closed tabs until you close the window. Reopening restores the query too. Switching tabs cancels unfinished command entry. |
| Open folders separately | Select folders or drives in the list. **Tabs** or **Ctrl+Enter** adds them to the current window. **Window** or **Shift+Enter** puts them in one new window. Each folder gets a tab in display order. |
| Search | **Ctrl+F**, **Ctrl+E** or **F3** focuses search. Type in a folder to filter its names. Choose **Search all drives** or **This PC** and type a filename to search the shared index. Each tab remembers its own search text. Returning to a tab refreshes the results. Navigating to another location, including Back or Forward, clears that tab’s filter. |
| Select with check boxes | Toggle **Item check boxes** beside **View**. Click a box or press **Space** in the list to toggle the focused row. Other selections stay in place. This setting applies to all tabs in the current window. Hiding boxes keeps the selection. When a folder refreshes or its sort order changes, the keyboard focus and the starting point for Shift-selection follow the same filenames and item types where they still exist. This includes unchecked rows. |
| Change the list | Click a column name to sort. Click again to reverse. **View** cycles through Details, Compact, Content, List and Tiles. Content shows a larger application icon and a second line with the path, shortened in the middle when space is tight. The eye shows hidden items and **Details** toggles the side pane when space permits. |
| Open the selection menu | Right-click a result or focus the list and press **Shift+F10** or the **Menu** key. Use the [file context menu](#file-context-menu) to open, copy, rename or compress items. Right-clicking a selected row keeps the batch. Clicking another row targets it alone. Right-clicking empty space clears the selection. |
| Select rows | **Ctrl+click** toggles individual items. **Shift+click** selects a range. With the list focused, **Ctrl+A** selects all visible rows and **Ctrl+Shift+A** clears the selection. Choose **Invert** or press **Ctrl+I** to swap selected and unselected results. |
| Select files or folders | Right-click in a folder list or press **Shift+F10** while the list has focus. **Select files only** and **Select folders only** replace the selection within the current filter. An empty group is disabled. |
| Select the same type | Right-click a single file and choose **Select same type**, press **Ctrl+Shift+I** with one item selected, or hold **Shift** while clicking **Invert**. This selects files with the same final extension, ignoring case. Files without extensions form one group. Starting from a folder selects all folders. Only the current filtered folder results participate. |
| Create a folder | Press **Ctrl+Shift+N** in a folder to start naming a new folder. In compact Files, focus the loaded folder list first. Press **Enter** to create it or **Esc** to cancel. |
| Work with a selection | **Enter** opens one item. Use **F2** to rename one item, **Ctrl+C** to copy files or folders, **Ctrl+X** to move files or folders and **Ctrl+V** to paste with the list focused. For **New folder**, **New text file** or **Rename**, type in the address field and press **Enter** or **Esc**. |
| Drag files to another app | In a standalone folder or all-drive search, drag a file or folder **icon** to a destination that accepts copies. To drag a selection, start on any selected icon. Hold **Alt** or **Ctrl+Shift** before pressing the icon to request shortcuts. |
| Drop files or folders | Drag items from Windows Explorer onto a folder row to copy into that folder, or onto the list background to copy into the current folder. Finish editing the address or a name first. |
| Copy paths as text | Select files, folders or drives. Choose **Copy as path**, use **Actions → Copy as path** in compact Files, or press **Ctrl+Shift+C** with the list focused. |
| Choose an app | Select one file and choose **Open with…** on the toolbar or **Actions → Open with…** in compact Files. Cancel to keep browsing. |
| Create a ZIP | Select files or folders and choose **ZIP**. Enter a name and press **Enter**. Clear the selection first to create an empty archive. |
| Inspect an item | Select a drive, one item or multiple items in a folder and choose **Properties**. Press **Alt+Enter** with focus on the list. In compact Files, **Alt+Enter** also works for a single item or a selection of up to 1,024 items. You can also choose **Actions → Properties**. |
| Open Network or Recycle Bin | Choose either destination from the sidebar or compact **Actions** menu. Windows opens a separate window and handles restore and network operations. |
| Open Windows options | Right-click either file list and select **File Explorer Options** or **Indexing Options**. These open Windows settings. VeyloraRx keeps its own view preferences and search index. |
| Open another Windows folder | In a standalone window press **Ctrl+L**, enter a registered name such as `shell:Libraries`, `shell:Recent` or `shell:AppsFolder`, then press **Enter**. The current tab and history stay in place. |
| Use a Windows feature | **Windows Explorer** shows the selected items in their containing folder for the full context menu, sharing, permissions and cloud provider commands. Clear the selection to open the current location. |

**New text file** creates an empty document in the current folder. Enter a single name. VeyloraRx appends `.txt` unless the name already ends in that extension, ignoring case. For example, `Notes.v2` becomes `Notes.v2.txt`. A conflicting file or folder is left untouched. The same command is available under **Actions** in compact Files.

Folder navigation accepts up to eight folders or drives. If the selection includes a file or exceeds the available tab slots, the whole selection stays in place. The first new folder opens immediately. Other tabs load when you select them.

Properties asks Windows for the selected path’s [registered property sheet](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow). Windows chooses the tabs for the file type and installed extensions. If Windows rejects the request, VeyloraRx reports the error and leaves the file unopened.

## New bitmap image

Open a folder, right-click the file list and choose **New bitmap image…**. In compact Files, choose **Actions → New bitmap image**. Enter a name and press **Enter**. VeyloraRx adds `.bmp` if needed. The new file contains a white 256 × 256 canvas in 24-bit colour. Use **Open with…** to choose an editor.

The worker writes and flushes a temporary file in the same folder before giving it the final name. An existing item keeps its name and contents. An interruption or a name conflict during publication can leave a `.VeyloraRx-*.partial` file for inspection. Use Windows Explorer for linked or provider-managed folders that reject this operation.

## Create shortcut

In the compact file list or a standalone Explorer window, select up to 1,024 files and folders, press **Shift+F10** and choose **Create shortcut** or **Create shortcuts**. For example, selecting `Guide.pdf` creates `Guide.pdf - Shortcut.lnk` in the same folder. The command requires a loaded folder and an idle transfer worker. It does not launch the item or replace an existing shortcut. Rename the existing shortcut first if you want another one.

To place links elsewhere, copy the selection, open the destination folder, press **Shift+F10** and choose **Paste shortcuts**. This uses the same source as Paste. A pending VeyloraRx selection takes priority. Hold **Shift** when choosing the command to read the Windows file clipboard instead. A pending cut remains staged. Creating links leaves the source items in place, and a later move can change where the links point.

The worker creates links in order and stops on the first collision, error or cancellation. Links already published stay in place. Two sources with the same leaf name produce a collision in the destination.

The worker saves the link to a new `.partial` file in the destination folder through a [Windows file stream](https://learn.microsoft.com/en-us/windows/win32/api/shlwapi/nf-shlwapi-shcreatestreamonfileex). It closes the stream and checks cancellation before publishing the final name. A crash or a competing write can leave a partial file. The original target stays in place.

## ZIP archives

Choose **ZIP** in the standalone toolbar or **Actions → Compress to ZIP…** in compact Files. With no selection the compact command is **New ZIP archive…**. Enter a single name. VeyloraRx adds `.zip` unless the name already includes that extension. The archive appears alongside the selected items. The operation leaves the originals and any existing destination untouched.

The worker validates up to 1,024 selected paths once and keeps them in selection order. It reads files through a shared 64 KiB buffer and clears the buffer before returning it to the pool. The path list is fixed for the operation. Other applications can still change files on disk.

A selected folder can contain more entries than the selection limit. VeyloraRx uses [automatic ZIP64 encoding](https://github.com/dotnet/runtime/blob/main/src/libraries/System.IO.Compression/src/System/IO/Compression/ZipArchive.cs) for large archives. There is no separate VeyloraRx limit on the total entry count or combined name length within the tree. The ZIP writer keeps directory records in memory until the archive closes, so large trees with long paths need more memory. For [Windows compression options](https://support.microsoft.com/en-us/windows/experience/storage-filemanagement/zip-and-unzip-files), choose **Windows Explorer** and use the selection’s context menu.

Ordinary folder trees include hidden items and empty folders, with a depth limit of 128 directories. Links, offline placeholders and items marked for recall are refused. ZIP modification years are limited to 1980 through 2107. Use Windows Explorer for provider-managed trees or other archive formats.

The worker writes a uniquely named `.VeyloraRx-<id>.partial` file, finishes the archive, flushes and closes the file, then renames it without replacing an existing item. Use **Cancel** in any Explorer window or **Actions → Cancel file operation** in compact Files to request cancellation between entries and data blocks. Compact Files and Explorer folder lists hide the active staging name during compression. After the operation stops, any remaining partial file is visible on refresh. An interruption can leave a partial archive containing private data. Do not treat it as a complete backup.

## Drive details

**This PC** shows free space, capacity and Recycle Bin usage beside mounted drives. Compact Files shows the same figures on the second line. Sync locations keep their own labels. A worker reads each visible drive once per refresh and shares the result across windows. After a VeyloraRx transfer finishes, even after cancellation or a partial failure, the next visible drive rows request fresh totals. A device change also invalidates pending results.

The first drive picker registers one desktop-wide [Shell change listener](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shchangenotifyregister) for the [virtual Recycle Bin](https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid#folderid_recyclebinfolder). Notifications invalidate the shared totals without rescanning sync roots or reloading folders. Changes before the next visible read share a redraw request. Use **Refresh** if Windows does not deliver a notification or another app changes disk usage outside the bin.

Windows reports [space available to your account](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getdiskfreespaceexw) and [the number and size of recycled items](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shqueryrecyclebinw) separately. A dash or **Unavailable** means the corresponding query failed. **Empty** means Windows reported zero items. Open **Recycle Bin** in Windows to inspect or restore items. The drive summary never reads deleted filenames or changes the bin.

## Show the selection in Windows Explorer

Use **Windows Explorer** in a window or **Actions → Open in Windows File Explorer** in compact Files. VeyloraRx captures up to 1,024 selected paths in display order. A shell worker resolves each path and calls [SHOpenFolderAndSelectItems](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shopenfolderandselectitems) with one absolute identifier or a common parent and its direct children. This also works for search results in one folder. The command does not open the selected files or change the clipboard.

If the selection is unavailable, exceeds the limit, spans folders or cannot be resolved, VeyloraRx opens the current location instead. From the drives overview the fallback is the default Explorer location. While one selection is resolving, another request opens its location directly.

## File context menu

Choose **Current folder properties** in a loaded folder to open its Windows Properties dialog even when a file is selected. The separate **Properties** command targets the selection. The current folder command is unavailable in drive search results and the drive overview.

Right-click a file or folder in either view, or use **Shift+F10** or the **Menu** key. The popup offers different commands according to the location and selection.

| Selection | Commands |
| --- | --- |
| One file or folder | **Open**, **Rename** and **Properties**. In a folder, **Create shortcut** writes a [Windows shortcut](#create-shortcut) beside the item. **Open file location** opens the containing folder in a new VeyloraRx window and selects the item. In a standalone window with a free tab, choose **Open file location in new tab** to select the item in its parent folder. Switch back to the original tab to resume your search. **Open with** is available for a file. |
| 1–8 folders or drives | **Open in new window** opens one tab per folder in display order. Standalone Explorer also offers **Open in new tabs** when every folder fits in the current window. Including a file removes both commands. |
| Up to 1,024 items in a folder | **Cut**, **Copy**, **Copy as path** and **Compress to ZIP**. Cut stages a move within VeyloraRx. It leaves the originals in place until you paste. |
| Folder list | **Select files only** and **Select folders only** act on all visible results, including rows outside the viewport. **Select same type** requires one selected item. **Select same size** and **Select same attributes** require one file. They match the exact byte length or the full Windows attribute flags across the filtered folder. Neither command reads file contents or identifies duplicates. |
| Folder background | **Paste here**, **New folder**, **New text document** and **New bitmap image**. Paste targets the open directory, even when another folder is selected. |
| Any list | **Refresh**, **Select all**, **Select none**, **Invert selection** and **Show in Windows Explorer**. Use Windows Explorer for sharing, deletion, provider commands and installed extensions. |

The popup checks the selection again after Windows returns the command. Changing the selected rows or replacing the folder view cancels the action. Reveal, session lock and shutdown dismiss the menu. Folder editing commands are unavailable during transfers and in drive search or the drive picker.

**Open file location** is available for a single item with a containing folder, including an indexed search result. The new window retains the originating view's hidden-item setting. Folder loading occurs asynchronously, and the window reports when the item is no longer available in the resulting view. Selecting multiple items or a drive root does not offer this command.

## View shortcuts

As a folder refreshes, a scrolled list follows its first visible file when items arrive above it. At the beginning of a list, new items remain visible. If the file disappears, the list uses the nearest available row position. Changing the sort order allows the list to follow keyboard focus again.

Each standalone Explorer window keeps its own view across tabs. Right-click the list or press **Shift+F10** and open **View** to choose an icon grid, Details, Compact, Content, List or Tiles. Check marks show the current layout and the settings for **Item check boxes**, **Navigation pane**, **Details pane**, **File name extensions** and **Hidden items**. The toolbar **View** button still cycles through layouts. Changing layouts keeps the current folder, filter and selection.

Press **Alt+P** to toggle the **Preview pane** or **Alt+Shift+P** to toggle the **Details pane** from the list, address field or search box. The pane appears when the window is wide enough. Holding the shortcut toggles it once. Choose either pane from **View**. Each window remembers its own choice while open. The Details toolbar button switches back from Preview. Windows-key and Ctrl+Alt combinations pass through the Alt shortcut handler.

With focus in the file list, hold **Ctrl** and scroll up to advance through Details, Compact, Content, List, Tiles and the four icon sizes from small to extra large. Scroll down to go back. Precision wheels accumulate partial steps separately in each window. The list reuses the current folder snapshot.

Use **View → Navigation pane** to hide the places list and give the file list more room. Turn it back on to show places when the window is wide enough. Other windows keep their own settings.

In either file list, right-click a folder listing or connected-drive search result and choose **Filter**. Toggle [Windows attributes](#search-metadata-and-text) to narrow the current search. For example, adding **Archive** to `ext:txt` keeps the extension and adds `attr:archive`. All checked attributes must match. Selecting one again removes that condition. Compact Files keeps the `/` drive prefix while there are search terms. **Clear search** removes the whole expression and returns to the folder or drive overview. For hidden or system files, first turn on **View → Hidden items**.

**File name extensions** starts on in every new window. Turn it off to shorten the name column for [common documents, images, music and video](../src/VeyloraRx/ExplorerFileName.cs). For example, `Agenda.pdf` appears as `Agenda`. Folders, dotfiles, unfamiliar suffixes and names such as `Agenda.pdf.exe` stay intact. The details pane, full paths, searches and file operations still use the original name. The setting applies to all tabs in the current window.

In a folder, use **Sort by** to choose Name, Date modified, Type or Size, then choose Ascending or Descending. Name and Type start in ascending order. Date modified and Size start with the newest or largest item. Selecting a checked sort option leaves the order unchanged. The drive overview and indexed search keep their own result order.

| Shortcut | View | What the row shows |
| --- | --- | --- |
| Ctrl+Shift+1 | Extra large icons | Largest artwork with a centred filename |
| Ctrl+Shift+2 | Large icons | Large thumbnails or application icons |
| Ctrl+Shift+3 | Medium icons | More columns with room for artwork |
| Ctrl+Shift+4 | Small icons | Dense grid with small icons and labels |
| Ctrl+Shift+5 | List | Small icon and a single full-width filename |
| Ctrl+Shift+6 | Details | Name, modification time, type and size in columns |
| Ctrl+Shift+7 | Tiles | Larger application icon, full-width name and a metadata or location subtitle |
| Ctrl+Shift+8 | Content | Larger application icon, columns and a path underneath |

Icon grids fill each column from top to bottom. Use the arrow keys to move between files or scroll horizontally to see more columns. The grid reuses the current directory, selection and [thumbnail preference](#cached-image-thumbnails). At high display scales the native list limits cell height to 255 physical pixels. The artwork fits the available space.

List and Tiles use a single vertical list. The headings still sort folder entries. Sync badges appear at the right edge of wide rows. With **Item check boxes** enabled, the checkbox stays to the left of the drag icon. Ctrl with a number alone still switches tabs.

### Cached image thumbnails

To use registered file type icons instead of previews, uncheck **View → Show thumbnails** in an Explorer window or **Show thumbnails** in the compact Files context menu. Each window starts with previews enabled and shares its setting across tabs. Changing the setting repaints the list and details without rescanning the folder. It does not clear the shared cache or cancel work requested earlier.

For supported preview formats, icons outside the 48–256 physical pixel range and icons requested with thumbnails off share a cache entry per extension and size. These requests use the Windows file association without opening the original path. Common text, source, project, configuration and archive formats such as TXT, MD, CSV, CS, JSON and ZIP share their Windows association icon at every size. Each ordinary child folder in a directory snapshot uses the same stock folder icon at a given size. Resolving these shared icons requires no filesystem lookup on the original path. Drives, reparse points and offline folders do not use the shared child folder key. Executables, DLLs, ICO files, Windows shortcuts, system consoles and unknown file types keep individual keys.

Large icon views, Content and Tiles rows and the details pane can show [cached Windows thumbnails](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellitemimagefactory-getimage) for ordinary image, video, audio and document files on fixed local drives. The shared icon worker checks the cache for requests between 48 and 256 physical pixels. Supported extensions include PNG, JPEG, GIF, BMP, TIFF, WebP, HEIC and AVIF. Video previews support MP4, M4V, MOV, AVI, WMV, MKV, WebM, MPEG and MPG. A cache miss falls back to the registered file type icon.

Local MP3, M4A, FLAC, WAV, WMA, AAC, OGG, Opus, AIF and AIFF tracks can show album artwork already cached by Windows. Artwork availability depends on Windows and the installed media handlers. VeyloraRx does not play audio, read tags or request new artwork from an online service.

Additional supported cache lookups include PDF, DOCX, XLSX, PPTX, ODT, ODS and ODP documents, HEIF and JPEG XL images, and DNG, CR2, CR3, NEF, ARW, ORF, RW2 and RAF camera files. Actual artwork depends on the thumbnail already available in Windows. VeyloraRx does not open Office, parse the document or decode the original photograph to populate this cache.

The shared cache holds up to 128 entries across windows. At capacity, a redraw triggered solely by the icon worker uses the images already present. A missing image shows the fallback symbol for that paint. This prevents one completion from starting another round of evictions and loads. A pending ordinary paint, such as a scroll or folder change, can still load missing icons.

Ordinary scrolling uses the least recently used entry by default. If consecutive misses revisit recently evicted items, the cache can retire a completed icon outside the newest 16 entries instead. This helps a repeated scan keep the icons it is about to request. The cache keeps 2,048 short eviction hints in 16 groups with one cursor per group (4,112 bytes of array data). Each capacity miss checks just one group of 128 hints. Hits from another window can interleave without resetting the scan detector. This retains no extra paths or native handles. Full file or process identity still determines every hit. A hash collision can only influence which item gets evicted.

When a folder update reports a different file size or modification time, standalone Explorer and the compact launcher request the latest cached preview on the next draw. They reuse the folder listing's metadata, so painting requires no additional file reads.

Use Refresh in the folder to retry supported file previews immediately, even if the file size and timestamp stayed the same. This also retries previous cache misses. Small icons, subfolders and other folders keep their entries. Indexed search results without folder metadata and unchanged files otherwise use the two-minute expiry, checked on the next lookup.

Thumbnail requests do not ask Windows to generate a new image. Remote files, offline placeholders and paths through reparse points do not use this thumbnail lookup. Preview shows one selection with a large square cached thumbnail or application icon, name and type. It respects the thumbnail setting and uses the same bounded worker cache as the rows. For full document content or uncropped images, use Windows Explorer.

## Shared folder notifications

Compact Files and standalone windows subscribe to a ReactiveUI.Primitives signal for each open directory. Matching paths share one Windows directory watcher across tabs and windows. A trailing separator is optional. Case remains significant to avoid conflating different directories on case-sensitive volumes. Aliases and junctions can still produce distinct paths.

The watcher starts before enumeration. Each subscriber queues work for its own folder worker and keeps its own filter, sort order, selection and cancellation. This shares notifications without coupling the lifetimes of independent reads. The final subscriber releases the native watcher. A watcher error retires that stream before subscribers reconnect and rescan. If registration fails, the folder stays readable and the next request retries attachment and refreshes the metadata.

Drive-index changes and connected-device changes use a shared UI-thread signal. Each OneDrive or Work Folders refresh publishes one lazy account lookup for the active views. The recursive drive index watches remain separate because they track the entire tree for the shared cache.

Each standalone window also subscribes to icon invalidations, transfer progress and completion on the UI thread. Closing a window releases its subscriptions before cancelling the worker. The shell keeps fixed subscription fields for pages, queries and selections. Recovery and window teardown stay synchronous. See the [Native AOT dispatch measurements](Native-AOT-evidence.md#shared-event-delivery).

The [watcher tests](../tests/VeyloraRx.Tests/FolderWatchHubTests.cs) count one watcher for two matching subscribers and zero managed bytes over 4,096 warmed notification deliveries to both. That measurement covers the shared signal and counter callbacks. Windows event creation, worker scheduling, enumeration and painting are outside the measurement.

## Selection during folder updates

Both file views keep selected items when you sort, refresh, change hidden item visibility or receive a background folder update. Compact Files also keeps your folder filter when you return from View. Reversing an unfiltered sort on the same snapshot maps selected indexes in place, separately for folders and files.

When an update moves a few selected items, the Name and Type views search the sorted snapshot for each exact name and kind. The filtered list translates those positions into visible rows without a second index. Size and modification time can change during a refresh, so those views check the current entries directly. Large selections use a single pass over the list.

If a selected entry disappears, the row that takes its place stays unselected. A batch keeps its surviving members. Newly arrived items stay outside a previously selected batch. An initially empty folder uses the usual first-row selection when files arrive.

When a transfer finishes, both file views request a fresh folder scan and discard any results queued before completion. This prevents an old filename from replacing the confirmed rename while the new scan is in flight.

The match uses the exact filename and file or folder kind in the same directory. This is a path-based selection. Replacing a file with another file of the same name and kind can retain selection. Renaming through VeyloraRx follows the new name after Windows confirms success. A rename by another application can clear the old selection. These rules apply to folder snapshots.

In a connected-drive search, both file views follow the exact full path while the index updates the same query. If two folders contain `Report.txt`, changing their order keeps the right copy selected. If it drops out of the results, the other copy stays unselected. Changing the query starts a fresh selection.

In **This PC** and the compact **Connected drives** list, account updates keep selections by exact path and location type. A cloud folder and a drive can point to the same path and still be selected independently. If an account moves or disappears, its old selection clears. A new account registered at the same path can retain the selection.

After Windows reports a device arrival or removal, reselect the locations you want. The refreshed list clears existing selections because a different device can take the same drive letter. This precaution applies to the location list, including cloud rows.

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

The directory listing supplies file attributes. A worker requests fast Windows [transfer](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-sync_transfer_status) and [placeholder](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-placeholder_states) properties for visible rows. Transfer errors and pending work take precedence over availability. For known types such as DOCX, PDF, JPG and MP3, files marked offline or requiring recall use the registered application icon. The file list passes only the extension to the icon worker. The same rule applies to file rows marked as reparse points and files with UNC paths. Unknown or executable types in these locations keep a fallback symbol. The cloud status indicator remains independent of the application icon. Each active sync view holds up to 256 status slots. Replacing the view discards queued work. Folder notifications refresh the view. If the provider changes its internal status without notifying Windows, use **F5**.

VeyloraRx uses the installed sync client. It does not sign in, change pinning, resolve conflicts or request file downloads during indexing. Use **Windows Explorer** for provider actions such as **Always keep on this device**, **Free up space** and sharing. Cloud items may be listed when you browse a folder even if a connected-drive search skips them.

## Browse in the compact launcher

Select **VeyloraRx File Explorer** or run `VeyloraRxCtl files` while VeyloraRx is running. The panel opens on the drive picker or your last location in this session. Enter a full directory path and press **Enter**, or select a drive and browse with the keyboard or mouse. **Up** moves to the parent. From a drive root it returns to the picker.

![Files in detailed view](Files.png)

| Task | How to do it |
| --- | --- |
| Open selected folders separately | Choose **Actions → Open in new window** or press **Shift+Enter** with the list focused. One new window opens with one tab per selected folder. The **Window** button opens the current location. |
| Open the selection menu | Right-click a result or use **Shift+F10** or the **Menu** key in the list. The same [file context menu](#file-context-menu) is available here. |
| Select more than one item | In the folder list, use **Ctrl+click** for individual rows or **Shift+click** for a range. **Ctrl+A** selects all results and **Ctrl+Shift+A** clears them. Choose **Invert** or press **Ctrl+I** to select just the other results, including rows outside the viewport. |
| Select files or folders | Right-click in a folder list or press **Shift+F10** while the list has focus. **Select files only** and **Select folders only** replace the selection within the current filter. An empty group is disabled. |
| Select the same type | Right-click a single file and choose **Select same type**, press **Ctrl+Shift+I** with one item selected, or hold **Shift** while clicking **Invert**. This selects files with the same final extension, ignoring case. Files without extensions form one group. Starting from a folder selects all folders. Only the current filtered folder results participate. |
| Transfer selected items | Use **Actions** to copy or move the selection. With the list focused, **Ctrl+C**, **Ctrl+X** and **Ctrl+V** work across the compact panel and separate windows. In the search box these shortcuts edit text. |
| Find a file in this folder | Type part of its name. Clear the filter to show everything again. |
| Change the list | Choose **View**. Switch between details and compact rows, show hidden and system entries or sort by name, newest modification, largest size or file type. Select the current order again to reverse it. Folders come first in either direction. |
| Copy a file or folder | Select an item and choose **Actions → Copy file** or **Copy folder**. Browse to another folder and choose **Actions → Paste here**. |
| Move a file or directory | Choose **Move to another folder** and then **Paste here** on the same volume. |
| Rename or create | Use **Rename**, **New folder**, **New text file** or **New bitmap image**, enter one name and press **Enter**. |
| Open the Windows shell | Use **Actions → Open in Windows File Explorer**. This is also the route for copying trees with links or cloud placeholders, crossing volumes during a move, deleting, editing permissions and using shell extensions. |

**Open with…** passes the selected file path directly to the [Windows application chooser](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shopenwithdialog) with [OAIF_EXEC](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/ns-shlobj_core-openasinfo). VeyloraRx requests no association change. If the chooser fails, VeyloraRx reports the error and leaves the file unopened.

### Copy files from Windows

Copy files or folders in Windows Explorer. Open the destination in VeyloraRx and focus the file list.

- **Ctrl+V** uses the Windows clipboard when there is no staged VeyloraRx copy or move. The standalone **Paste** button works the same way.
- Both file lists share the same Ctrl+A, I, C, X and V bindings. Holding a key does not repeat the operation. Ctrl+Shift+X is unassigned. Alt and Windows-key combinations pass through. Search and address fields keep their native editing shortcuts.
- **Ctrl+Shift+V** always reads the Windows clipboard. You can also hold Shift while clicking **Paste** in a window or use **Actions → Copy from Windows clipboard** in compact Files.
- An external paste always copies, even when the source application requested a move. The source files and any staged VeyloraRx transfer stay intact. Use Windows Explorer to complete an external move.

The command accepts physical file lists in Windows Unicode or ANSI format up to 1 MiB and 1,024 entries. It rejects the entire list for malformed headers, missing terminators, relative paths or volume roots. Quoted text, virtual attachments and links to cloud content without local paths cannot be pasted this way. The destination must be a loaded folder. An existing destination item stops the transfer without overwriting it.

### Copy files to Windows

In connected-drive search results, select up to 1,024 files from any combination of folders. Use **Ctrl+C**, the context menu or **Actions → Copy** in compact Files. Open a destination folder before pasting. Search results cannot receive a paste, and the Actions menu keeps the previous folder out of scope. To move or rename a file, use **Open file location** first.

Choose **Copy** or press **Ctrl+C** in either file list, then paste in Windows Explorer or another app that accepts files. VeyloraRx puts the selected paths on the Windows clipboard as [CF_HDROP](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard#cf_hdrop) in display order. Other apps can read these paths. Copying the list does not open file contents. The receiving app handles the transfer.

The list can contain up to 1,024 paths and occupy up to 1 MiB including the header and terminators. If Windows cannot accept the list, VeyloraRx alerts you and keeps the selection available for internal paste. Retry **Copy** before pasting in another app.

**Copy as path** puts one quoted absolute path per line on the Windows clipboard in list order. It works across drive search results and leaves any staged copy or move intact. Copying text uses paths already in the view without opening the files. If the selection exceeds 1,024 items or the formatted text exceeds 524,287 UTF-16 code units, the command rejects the entire selection before writing.

For two to 1,024 files and folders with the same parent, **Properties** requests a [merged Windows property sheet](https://learn.microsoft.com/en-us/windows/win32/api/shlobj/nf-shlobj-shmultifileproperties). A background worker verifies the parent of every selected item before creating a [shell data object](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shcreatedataobject). The command leaves the clipboard alone. A failed request reports an error without opening separate dialogs. Use Windows Explorer for selections across folders.

Select up to 1,024 items in a folder in either surface for a batch. Open, Open with and Rename apply to one selected item. A selection spanning several drive search results cannot be transferred as a batch. This limit bounds path capture on the window thread. A new filter or navigation can clear a batch. Refresh keeps surviving entries. Once you choose **Copy** or **Cut**, navigation and sorting leave those captured paths intact. Files and folders can be copied together. Use **Windows Explorer** for larger selections.

### Drag files between apps

Drag from the icon at the left of a row in any view. Select multiple items with check boxes, Ctrl or Shift first, then release the modifier before starting the drag. Clicking a selected icon without dragging leaves just that row selected. Dragging outside the icon area keeps the list’s normal selection behavior. Start in a loaded folder or in all-drive file results after finishing any edits. The drive overview cannot start a drag. Indexed results use the paths already in the shared catalogue. Changing the query or receiving a replacement projection cancels a pending press. Results may become stale if a file changes before the destination opens it.

For shortcuts, hold [**Alt**](https://support.microsoft.com/en-us/accessibility/windows/keyboard-shortcuts-in-windows) or **Ctrl+Shift** before pressing a selected icon and drag to a Windows destination that supports links. The initial press chooses the operation for the entire drag. A plain left-button drag offers only a copy. A shortcut drag offers only links. Neither offers a move. To change the operation, press **Esc** and start again.

To let the destination choose between **Copy** and **Create shortcut**, drag a file icon with the **right mouse button** and no modifiers. A compatible destination may show a menu when you release the button. The destination controls which [drop effects](https://learn.microsoft.com/en-us/windows/win32/com/dropeffect-constants) it supports. VeyloraRx offers no move operation. Releasing without dragging opens the file list’s context menu and preserves an existing batch if you clicked one of its selected icons. Pressing the other mouse button during the OLE drag cancels the offer.

Press **Esc** to cancel. Revealing Windows, changing sessions, quitting or closing the source window cancels a pending icon press and marks any active drag for cancellation. VeyloraRx checks the recovery event before starting and at each [Windows drag decision](https://learn.microsoft.com/en-us/windows/win32/api/oleidl/nf-oleidl-idropsource-querycontinuedrag). A reset of the recovery event cannot reauthorize a cancelled offer. Each new gesture gets an independent decision.

Windows asks for a decision when input changes. An idle drag or an unresponsive destination can delay the loop’s return. The independent recovery guard stays available. A cancellation cannot reverse a drop already accepted by the destination.

When the pointer crosses the system drag threshold, VeyloraRx sends up to 1,024 paths in a single Unicode file list of up to 1 MiB. It uses a [Windows data object](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shcreatedataobject) and the [shell drag loop](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shdodragdrop). Preparing the offer reads no file contents and leaves the clipboard and pending paste selection alone. Press **Esc** to cancel the Windows drag. The destination controls any subsequent copy or shortcut creation, including conflict prompts, cloud downloads and completion. **Drop accepted** and **Shortcut drop accepted** report acceptance only. If the destination returns no effect, multiple effects or an unoffered effect, VeyloraRx reports **Drag cancelled**. This status cannot undo work performed by another application.

A standalone window accepts [Windows file drops](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-dragacceptfiles) after a folder loads. A drop on a visible folder tab copies into that tab without switching to it. Sidebar folders and detected sync roots also accept copies. This PC, Network, Recycle Bin and the all-drive search button reject drops. A drop on a visible folder row targets that subfolder, regardless of the selected row. Dropping on a file or on empty client space copies into the current folder. Drops outside the client area are ignored. The window maps the [drop point](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-dragquerypoint) using the [first visible item](https://learn.microsoft.com/en-us/windows/win32/controls/lb-gettopindex) and [current row height](https://learn.microsoft.com/en-us/windows/win32/controls/lb-getitemheight), then resolves the filtered or sorted row before handing the destination to the worker. Drive overviews and all-drive search results have no destination. Drops on the dock or compact panel continue to save shelf references.

Each drop copies the source items without replacing a staged copy or move. VeyloraRx accepts up to 1,024 filesystem paths in a [DROPFILES](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/ns-shlobj_core-dropfiles) block of up to 1 MiB. Another active transfer, an oversized batch or a relative path prevents the drop from starting. A later file conflict stops the worker and leaves completed copies in place. For incoming virtual attachments, moves or links, use Windows Explorer.

Single files and folder trees use the same source checks. A linked, offline or recall-on-access source stops the copy before that item is staged. Use Windows Explorer for provider-managed items. The Downloads shortcut and default search roots use the [registered Windows Downloads folder](https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid). If Windows cannot resolve the location, a drop there is rejected and default search skips that root.

Folder copy creates a new tree without merging into an existing directory. It includes hidden files and empty folders. It checks the resolved source and destination paths before starting to prevent copying a folder into itself. The worker streams one entry at a time, with a limit of 128 folder levels including the selected root. A reparse point, offline entry, recall flag or inaccessible child stops the copy. Use **Windows Explorer** for provider-managed trees, junctions, deeper trees and specialized metadata. A folder copy does not clone directory security descriptors or timestamps.

### Transfer progress and cancellation

During a copy, move or ZIP operation, every VeyloraRx Explorer window shows progress and a **Cancel** button in its footer. Compact Files shows progress in the empty search field and offers **Actions → Cancel file operation**. Typing a filter hides the hint and leaves the transfer running.

The item count tracks the selected files and folders. A folder counts as one item once its entire tree has been processed. Copies count [completed Windows chunks](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-copyfile2_message). ZIP operations count uncompressed input bytes. Moves report completed items. There is no preliminary size scan. The worker limits progress messages to eight per second and keeps at most one pending during normal transfer. Only the desktop thread formats the shared label and updates windows.

Cancellation takes effect at the next supported checkpoint. Completed moves stay in place. An interrupted ZIP can leave a private partial archive.

The compact panel and every window share one pending copy or move selection and one active transfer. You can paste a batch into the compact panel. The worker transfers items sequentially and stops at the first error or cancellation. Completed items stay in place. After a partial move or copy from a VeyloraRx selection, paste again to retry only the remaining items. A successful copy keeps the full selection available for another paste. Drops and imported Windows clipboard batches leave the pending selection alone. A second operation cannot replace an in-flight transfer. **Cut** stays inside VeyloraRx. **Paste** uses the staged selection even if another program changes the Windows clipboard. The worker rejects existing destinations. A move or rename that Windows has already completed cannot be cancelled retroactively. Check VeyloraRx notifications for errors.

### Copy recovery

VeyloraRx copies each selected file or folder to a temporary sibling named `.VeyloraRx-<id>.partial`. It reuses the temporary name for the next item after the previous rename succeeds. The worker checks cancellation before renaming the completed item to its final name. If another program created that destination in the meantime, the rename fails and preserves the other program’s item.

VeyloraRx folder views omit the active temporary name. Windows Explorer can show it during the transfer. After a cancellation, error or process exit, refresh the destination to check for a retained partial file or folder. It can contain sensitive data. The original source stays in place. After restarting VeyloraRx, select the unfinished items again and copy them to the same destination. A retry starts each unfinished item from the beginning.

The Native AOT probe in `tools/ProbeCopy.cs` interrupted a local folder copy after two of 512 entries. The final name remained free and the retry verified all 512 files against the originals. This checks process interruption on a local drive. Power loss and network disconnects still need separate testing.

### Folder updates

The folder worker watches the directory before reading it and reuses the snapshot for filter, density and sort changes. If the first read is still running, typing a filter or changing the sort keeps that read alive. The worker applies the newest request to the result. Navigation, visibility changes and explicit refresh still cancel the old read. Switching direction keeps the same metadata and reverses the folder and file groups independently. Changing columns sorts a separate copy. A single metadata pass retrieves names, sizes, directory flags and timestamps. Filtering maps each visible row back to its entry in the current sort order. A continuous run of matches needs only a start and count. Scattered matches use [16-bit offsets](Native-AOT-evidence.md#wide-folder-filters) across the full snapshot. The view records the first match at least 65,536 positions from the start so selection lookup searches only the relevant sorted range. Row and column caches are created on first use and hold up to 32 entries each. Compact rows skip size and date formatting. Icon requests use the shell and application icon cache. The list keeps the first 100,000 visible entries in enumeration order before sorting. **Partial list** indicates more entries exist. Open Windows File Explorer to browse the rest.

## Search connected drives

Type `/invoice` in the launcher or compact Files panel, type `invoice` in a window at **This PC**, or use `VeyloraRxCtl search /invoice`. The first files-only search in a session starts a worker for ready fixed, removable and mapped drives. Ordinary launcher startup and opening the browser do not start that scan. A first scan takes time and may contact mapped network storage. Cached filenames can appear before the scan completes. Select the index status row to open Files.

Ordinary filename searches do not read file contents. The windows and compact panel combine live changes and drive matches. Ordinary launcher filename search also includes the local launcher inventory. The launcher initially shows up to 60 distinct file matches. Select **Show more files** at the bottom of the list to extend the search by another 60. Repeat until no continuation appears. The worker reruns the query against the latest index, so files can move if the index changes. A new search resets the batch size. Indexed searches inside the compact panel and independent windows still show up to 60 targets. The drive scan skips inaccessible directories and hidden, system, offline and recall-on-access entries. Reparse points are skipped unless Windows identifies a fully available [cloud placeholder](https://learn.microsoft.com/en-us/windows/win32/api/cfapi/nf-cfapi-cfgetplaceholderstatefromattributetag). The browser's visibility option applies to that folder view only. The scan has a 48 MiB packed page budget divided across ready drives. This does not cap total process memory. The active snapshot, a replacement under construction, database serialization and the separate launcher index can coexist. **Partial index** can indicate a budget limit, watcher failure or cache error. A completed scan cannot guarantee access to every file.

### Search metadata and text

In a folder, type an expression into the search box to filter that folder. At **This PC**, use it directly to search the shared drive inventory. Prefix it with `/` in the launcher or compact panel for drive search. All conditions must match. Matching ignores case. Use double quotes around a phrase.

| Example | Matches |
| --- | --- |
| `*.pdf` | Names ending in .pdf |
| `glob:"weekly report-??.csv"` | A weekly report with two characters after the hyphen |
| `/report*.txt content:approved` | Indexed text files whose names start with report and whose contents include approved |
| `name:"weekly report" ext:txt` | Text filenames containing the phrase |
| `path:"D:\Projects" ext:cs content:"FileStream"` | C# files with that path fragment and literal text |
| `ext:log size:>=1MB modified:>=2026-01-01` | Log files at least 1 MiB modified since midnight UTC on that date |
| `ext:pdf attr:pinned` | PDF files marked to stay on the device |
| `attr:offline` | Files with the Windows Offline flag in the current listing |
| `attr:readonly attr:archive` | Files with both attributes set |
| `/ext:md content:"release notes"` | Markdown files on indexed drives containing the phrase, from the launcher |

Use `*` for zero or more characters and `?` for one UTF-16 code unit. A wildcard term matches the whole filename, including its extension. Quote a pattern containing spaces. Use `glob:README` for an exact name, `name:read` for a literal fragment and `path:` for a separate path condition. A pattern of `*` includes extensionless names. A pattern of `*.*` requires a dot. Type `*.md`, `report?.pdf` or `?otes.md` directly in the launcher. Keep the leading `/` for literal drive searches, filters, or patterns that could be interpreted as calculations, help or other launcher commands.

Size accepts bytes, KB and MB in powers of 1,024. Use `<`, `<=`, `=`, `>=` or `>`. A date without a time means midnight UTC. An unqualified word alongside an operator is another filename condition.

Use `attr:` with `pinned`, `unpinned`, `offline`, `readonly`, `hidden`, `system`, `archive`, `compressed`, `encrypted` or `reparse`. Each term requires its flag. Unknown or empty attributes return no files. These are Windows file flags. They do not describe transfer progress or sync errors.

For cloud files, search the open folder. Enable **Hidden items** to include hidden and system entries. Attribute searches use the current folder snapshot and do not read file contents. Size, date and content filters skip offline, recall and reparse entries. Drive searches check live attributes on indexed file candidates only. The index omits some entries, including offline files. Add a name or extension to narrow a broad drive search.

The worker uses a required filename, wildcard or extension fragment to skip unrelated pages. On pages of at least 256 filenames, single ASCII characters select groups containing a matching character signature. Two-character queries intersect both masks and check the pair against the existing three-character table, including matches at the start of a name. Longer ASCII searches use triples. Queries containing non-ASCII text skip groups containing only ASCII filenames. Both result collection and metadata searches check those groups in original order. Every candidate still needs an exact substring match. All-digit searches use ordinal comparison. Other searches retain case-insensitive ordinal matching. The [grouped search measurements](Native-AOT-evidence.md#grouped-filename-search) include the extra memory cost.

Folder filters reuse the folder's size and modification time. Drive filters read those values on demand after path checks. Only `content:` opens files for text matching. Narrow by extension or path first, especially on mapped drives. A broad text search can read many files. The result limit applies after filtering.

Combine several terms to require all of them in the same file. For example, `ext:md content:"release notes" content:Windows` finds Markdown files containing both phrases in either order. The worker opens each candidate once, remembers which terms matched and stops when it has found them all.

Text matching streams UTF-8 and BOM-marked UTF-16 and UTF-32 in either byte order. The decoder keeps partial Unicode characters and enough overlap for phrases that cross a block boundary. It skips inaccessible, offline, recall-on-access and reparse files. NUL characters and decoding errors can reject binary data. This is a literal text scan with no extraction from PDF, Office or archive formats. The database stores no file bodies or text snippets. New input can cancel between reads. A synchronous operating system read may still have to finish.

The first operator search on connected drives requests separate size and last-write notifications. A write schedules a refresh without treating a parent directory timestamp as a folder move.

If a write watch cannot start, file-only Search and Settings show how many roots are waiting. A completed drive index appears as **Partial index** while retries are pending. Its file count stays visible. VeyloraRx retries only the failed roots after 250 ms, then doubles the delay up to one minute. Each recovered root prompts a fresh query to pick up writes missed during the gap. Failed attempts release their watchers and leave the filename index in place. No retry starts a drive scan. Once every write watch is active, the original scan status returns, including any independent traversal gaps.

Replacing a generation or losing native events cancels pending retries. Windows may merge or delay events. Use refresh to check a provider that does not deliver them.

**Actions → Refresh** reloads a folder. The file browser separately watches folder names, timestamps, size and attribute changes. A disconnected or inaccessible location offers **Return to drives**.

Drive search watches file and directory names and visibility attributes. Moving a folder retires the old paths together. The worker walks only the incoming subtree and ignores results that a newer change has replaced. A hidden parent or an ordinary link blocks traversal. Duplicate paths and stale descendants no longer use up the 60 available places. Use **Refresh apps and files** to repair missed changes or refresh a reconnected drive.

If Windows reports lost events or the watcher's change list fills up, drive search stops returning that generation's cached and live names. It requests one rebuild even if a metadata read is still waiting. A rebuild can wait for a drive scan already in progress. During automatic repair, explicit repair and device changes, results return as the worker checks each drive. The worker uses the saved pages to avoid rewriting identical data. Normal startup still shows cached results first. While checking each volume, the worker compares each fresh group of up to 2,048 file paths against the same validated page. An exact match in order, spelling and case reuses the packed bytes and search filter. A mismatch rebuilds that page. Repair scans always pack fresh pages.

## Cache and privacy

### Drive cache controls

In Settings, turn **Save drive cache on disk** off to keep new drive scans in memory. This preference survives restarts. An active index restarts its scan and all windows share the new results. An idle index stays idle. Turning the option back on allows the worker to save results again.

Existing cache files remain on disk. A write already committed can finish checkpointing. This switch applies only to the connected drive index. The separate launcher inventory and normal folder views keep working.

Choose **Rebuild drive cache** in Settings or type `>rebuild drive cache` in the launcher and press Enter. The command opens `/` search, even on first use. It withdraws old drive matches and scans the connected drives again using the current storage preference. A pending filesystem call can delay the new scan. Check the status in Settings or drive search for partial results.

### Storage and volume identity

With persistence enabled (the default), ReactiveDB stores packed filename and directory metadata under `%LOCALAPPDATA%\VeyloraRx\Search`. All Explorer windows, the compact panel and launcher search share one active database, normally `Files.dbrx`. The catalog opens it once per refresh, with a header and page keys for each root and volume serial. Writes run one at a time. Earlier per-drive databases are ignored and left intact. Opening another window creates no extra database or recursive drive scan. A missing or zero serial keeps that drive in memory only. These identifiers help distinguish reused letters but are not unique credentials. On a Windows device arrival or removal, the active drive worker withdraws the drive search snapshot and requests cancellation before rediscovering the roots. The next scan waits for any outstanding filesystem call to return. Ordinary refresh requests coalesce without cancelling the current pass.

Existing uncompressed pages remain readable. On write, the cache tries fast Brotli compression for pages of at least 1 KiB and keeps it only for a saving of at least one eighth. Reopened pages return to their original packed layout before searching. Old versions may reject the compressed format. Compression does not encrypt the paths.

After volume discovery, watcher setup and cache restore, up to two drives enumerate concurrently. Each enumerator buffers at most 2,048 uncompressed filenames for packing. A single drive uses the existing worker directly. Other drives can publish results while one enumeration stalls. Published pages stay in discovery order regardless of which drive finishes first. The catalog serializes callbacks and shares one ReactiveDB writer.

Two blocked enumerations can still delay later roots. Drive discovery, watcher setup and serial queries can also block. Cancellation prevents late publication and waits for outstanding workers before the next generation. It cannot interrupt a synchronous filesystem call already in progress.

For a drive with a nonzero serial, the worker checks its identity again on cache restore, before each streamed batch, after enumeration and after acquiring the database writer. A mismatch during enumeration withdraws that root's results and leaves its previous cache entry intact. This cannot detect every change, including a swap back between checks or a network remapping without a device event. The separate personal launcher inventory may still contain stale paths.

The cache is local, unencrypted and retained across restarts and disconnections. It contains paths that can reveal sensitive names. To clear it, quit VeyloraRx, check that Windows controls are available and remove the cache files and their sidecars from this Search directory only. The next files-only query rebuilds the cache. Leave the rest of the VeyloraRx data directory intact. If the database cannot open, the worker preserves it and tries a fresh in-memory scan. If the database opens but one volume contains a malformed page, the worker keeps the other volumes available and replaces the affected record after a successful scan and identity check.

### Explicit drive search allocations

For a packed candidate, the search worker joins the folder and filename in a temporary span. Paths through 512 characters use the stack. Longer paths borrow a buffer and return it even on cancellation. A path term can cross the folder separator. The worker checks live changes, path predicates and duplicate hits before creating a string for a metadata check, content read or result. Already materialized live paths are reused.

A Release probe searched 65,536 synthetic files in 128 groups of 512 with persistence off, tiered compilation off, ten warmups and 25 measured queries per term. The table shows mean managed bytes allocated on the searching thread. It excludes indexing, database reads and rendering.

| Query | Hits | Before | After |
| --- | ---: | ---: | ---: |
| `path:absent` | 0 | 7,824,392 | 1,096 |
| `ext:txt path:Group127\` | 60 | 7,779,440 | 17,584 |
| `name:Entry ext:log` | 0 | 7,824,584 | 1,288 |

Timings varied with concurrent build activity. For example, median latency for the third query was 8.00 ms before and ranged from 3.57 to 27.05 ms over three runs after the change. Allocation counts stayed constant across those three runs. These samples do not establish a latency improvement. TUnit checks a 16 KiB ceiling for a warm query rejecting 2,048 entries.

### Filtering live file changes

Filename, metadata and text queries check live changes before the packed drive pages. The worker copies at most 64 path references into a local buffer per lock acquisition, then releases the watcher lock before running the query predicates. It keeps scanning when early candidates fail a filter. Once it has 60 results it can skip the remaining names. A query with no matching filenames still checks for cancellation or newer input between batches.

A rename suppresses both names under one lock. When only capitalization changes, results keep the newest spelling, including paths discovered beneath a renamed folder. The watcher charges each case-insensitive path once. It reuses one metadata batch of up to 128 entries and checks cancellation between paths. Missing, denied and excluded files no longer trigger a second lookup as potential directories. Eligible directories still pass root and ancestor checks before traversal.

When a live scan encounters a newer event for the same directory or an ancestor, it stops opening and advancing that branch, including folders containing only subdirectories. Unaffected siblings remain searchable. The worker checks a sequence number before taking the watcher lock and reuses a directory check until the next event. Metadata is revalidated before publication. A synchronous filesystem request already in progress must return before the worker can stop.

Insertion, suppression, metadata publication and retirement invalidate a suspended search. If the live list changes during filtering, the catalog discards the partial results. Watcher notifications schedule a refresh. The [concurrency tests](../tests/VeyloraRx.Search.Tests/DriveVisitTests.cs) include a second thread renaming a candidate during filtering, overflow, cancellation, a late match and an allocation check.

The filename offset is recorded once when a watcher verifies a path. A negative offset marks a suppressed path. This replaces the visibility flag in the existing table, so no separate strings or persisted indexes are required. The ordinary filename search reuses one callback and a list of at most 60 paths. The [catalog tests](../tests/VeyloraRx.Tests/DriveCatalogTests.cs) send 96 real file changes through a private watch, supersede a search between batches and verify that the next query still returns the expected files.

#### Live filename timings

Three alternating pairs of Windows x64 Native AOT processes searched 8,192 synthetic paths. Each measurement used one warmup and seven rounds of 32 searches. The table gives the median of the three process medians. The original path used a single lock and extracted the filename on each query. The updated path uses the recorded offset and releases the watcher lock between batches.

| Query | Previous µs | Updated µs |
| --- | ---: | ---: |
| No match, `absent` | 379.73 | 270.89 |
| Last entry, `entry8191` | 317.72 | 208.67 |
| First 60 matches, `entry` | 6.13 | 6.13 |

Both loops used zero managed bytes per query on the calling thread with a reusable list. The timing excludes watcher setup, metadata verification, ReactiveDB, packed page traversal, result construction and display. These numbers cover the live change list only. They do not measure keystroke-to-paint latency.

#### Filtering with metadata and text predicates

The [Native AOT probe](../tools/ProfileOverlay.cs) publishes 8,192 synthetic changes through the watcher callbacks. It compares the previous collect-all loop with the bounded visitor on the same verified names. Each process runs one warmup batch and seven measured batches of 32 searches per case. Results below are the median of three process medians on Windows x64.

| Stopping position | Collect all, µs | Batched, µs | Collect all, managed bytes | Batched, managed bytes |
| --- | ---: | ---: | ---: | ---: |
| 60 | 840.47 | 6.64 | 131,360 | 0 |
| 8,192 | 880.02 | 867.86 | 131,360 | 0 |

The full traversal timings overlap. The main latency saving comes from stopping early. Byte counts cover traversal on the calling thread with a prebuilt callback. Parsing, allocating final results, file reads, database access and rendering are outside the measurement. Run `dotnet publish tools/ProfileOverlay.cs -c Release -r win-x64 -o artifacts/overlay`, then `artifacts\overlay\ProfileOverlay.exe`.

### Folder path filters

Use `ext:` or `ext:.` to find names without an extension in folders and indexed drives. Combine this with other terms, for example `name:read ext: content:needle`.

Folder searches check snapshot metadata first. A `path:` condition uses a stack buffer up to 512 characters including separator capacity, then a cleared array pool rental for longer paths. Only candidates that survive the filters and need a content read require a full path string.

Run the [Native AOT probe](../tools/ProfileContent.cs) with `--folder-paths` to repeat the filter measurements without disk I/O. Each Windows x64 run measures 100,000 evaluations of one synthetic row after warmup. These ranges cover two runs of each build in alternating order (baseline, updated, updated, baseline).

| Predicate | Previous median ms | Updated median ms | Previous bytes | Updated bytes |
| --- | ---: | ---: | ---: | ---: |
| Matching path and extension | 12.65–20.07 | 12.63–12.77 | 8,000,000 | 0 |
| Missing path and matching extension | 12.48–18.68 | 12.93–14.15 | 8,000,000 | 0 |
| Size rejects content candidate | 6.87–7.74 | 3.49–3.77 | 8,000,000 | 0 |

Path timings overlap. These figures isolate predicate costs and omit enumeration, query parsing, content reads, result storage and rendering.

## Text search costs

The [Windows x64 Native AOT probe](../tools/ProfileContent.cs) compares the original per-term reader with the single-pass scanner. Each case puts all matches at the end of a UTF-8 file. The first read is 4 KiB. Only an unfinished search rents a 32 KiB read-ahead buffer. The scanner checks for cancellation and replacement before inspecting metadata, before opening the file, after opening it, after each read (including partial reads and EOF) and between 4 KiB decode blocks. A replacement stops the search even when the late read contains the last required match. Short reads accumulate until the window fills or a zero-byte read signals EOF. The decoder preserves incomplete Unicode scalars and the scanner clears rented buffers before returning them. A synchronous Windows operation already in progress can delay cancellation until it returns.

| Prefix | Terms | Previous µs | Single pass µs | Previous bytes | Single pass bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 KiB | 1 | 48.93 | 48.57 | 12,672 | 232 |
| 1 KiB | 3 | 144.29 | 53.39 | 38,016 | 232 |
| 128 KiB | 1 | 438.76 | 382.88 | 12,672 | 232 |
| 128 KiB | 3 | 1,323.94 | 988.74 | 38,016 | 232 |

Each time is the median of three process medians. Each process warmed each query once, then timed seven batches of 512 searches. Run order was new, previous, previous, new, previous, new. The three-term case includes a Greek literal and reverses the file order. The byte counts measure managed allocations on the search thread after warmup. They exclude parsing, initial pool allocation, index traversal and rendering. The small single-term timings overlap. These measurements do not predict cold disk, network or end-to-end input latency.

To run against the current scanner, publish `dotnet publish tools/ProfileContent.cs -c Release -r win-x64 -o artifacts/content-probe` and run `artifacts\content-probe\ProfileContent.exe`. The probe creates two synthetic text files under a new temporary directory. [TUnit](../tests/VeyloraRx.Tests/TextFileSearchTests.cs) checks a warm allocation budget below 1 KiB per file over 16 matches and exercises split scalars at both buffer boundaries.

### Incremental drive commits

Each drive has a header keyed by normalized root and one row for each packed page. Page keys append a NUL separator and an invariant decimal ordinal. The header stores the page count and optional journal position. The worker compares packed bytes against the transaction snapshot, upserts only changed pages, removes surplus ordinals and commits the header atomically. A reader resolves every page from one immutable snapshot. Missing pages, malformed counts and incompatible page versions invalidate the generation. Older single-row caches remain readable and migrate on the next changed write.

The [Native AOT probe](../tools/ProfileDriveCommit.cs) uses 131,072 synthetic names, 64 packed pages and adaptive Brotli on Windows x64. It alternates one filename in the last page and advances the cursor. Each layout ran in four fresh processes, each with a new database, one warmup change and seven measured changes. These medians use 28 commits and four post-checkpoint reopens per layout. Managed allocations are process-wide. File growth measures logical bytes across the fixture directory.

| Metric | Single drive row | Header and page rows |
| --- | ---: | ---: |
| Changed-page commit | 48.95 ms | 4.07 ms |
| Managed bytes per commit | 11,275,824 | 154,272 |
| File growth per commit | 2,829,441 B | 44,529 B |
| Checkpoint bytes | 2,829,406 | 2,830,751 |
| Reopen | 33.74 ms | 36.96 ms |
| Keyed generation lookup | 0.021 ms | 0.028 ms |

The change reduces work on partial updates. The ReactiveDB orchestrator is tracking the slower reopen in [issue #828](https://github.com/ChrisPulman/ReactiveDB/issues/828). This workload excludes drive enumeration, process startup and UI rendering. A separate TUnit test copies the committed checkpoint and journal segments before and after a shrinking update while the writer remains open. Both copies recover their corresponding page sets, journal positions and independent drive data. This checks replay at commit boundaries. Physical power loss during a write remains unqualified.

### Cursor-only commits

A cursor update changes only the header when all page bytes and ordinals already match. ReactiveDB durably records the transaction before the index worker closes the cache. VeyloraRx schedules a full checkpoint on close when pages change, a generation is created or migrated, or a commit reaches a multiple of eight in the shared database version. This spreads the cost of compaction across drives and opens. The database and its journal files must stay together. Copying only the base file can lose the latest watermark.

The [commit benchmark](../tools/ProfileDriveCommit.cs) accepts `--cursor`. On Windows x64 Native AOT with local ReactiveDB `12691021e`, each policy ran twice in separate processes with 16 open, update and close cycles each. Each run used 64 pages of 2,048 synthetic filenames and verified the saved position on every reopen. The commit measurement includes a generation lookup, one header update and disposal. Allocation totals cover the managed process during that interval.

| Policy | Median open | Median commit and close | Mean commit and close | Median allocated | Mean allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Checkpoint every close | 26.53 ms | 61.71 ms | 62.86 ms | 5,680,232 B | 5,695,636 B |
| Periodic cursor checkpoint | 25.57 ms | 4.40 ms | 9.41 ms | 24,760 B | 740,412 B |

The longest observed periodic commit and close was 47.97 ms. These samples include the periodic checkpoints. Timing varies with machine load. They measure cache costs separately from MFT reads, user access checks and rendering.

### Recovery and reopen costs

If a valid database contains a damaged drive header, missing page or incompatible page, a read rejects the generation before exposing its cursor. The scanner can still restore other drives. After a successful scan, the writer replaces the affected header and its pages together. It finds orphan rows using the complete root and NUL separator, so similarly named volumes stay independent. Cancellation before publication leaves the prior database state intact. This repair requires a readable database.

If ReactiveDB rejects the primary checkpoint or journal with an invalid-data error, the catalog leaves the original files in place and builds a fresh shared index in `Files.recovered.dbrx`. The error can also indicate an unsupported data format. This is a new scan of accessible drives. It cannot recover unavailable files from the rejected database. Once the replacement exists, subsequent refreshes and restarts use it directly. The old checkpoint and journal may still contain historical filenames.

A sharing violation, blocked directory or permission failure does not trigger a replacement. If the replacement itself is unreadable, the catalog keeps search in memory and reports a partial index. It never creates a chain of fallback databases. Memory-only mode skips both paths.

The [reopen probe](../tools/ProfileDriveCommit.cs) separates opening the database, retrieving the generation by key and validating all packed pages. Opening includes VeyloraRx's JSON converter and Brotli decompression. Validation rebuilds the in-memory search filters. The new converter decodes compressed Base64 into a rented buffer and clears it on return. Only the decompressed bytes need to survive with the generation.

Four fresh Windows x64 Native AOT processes per variant each ran one initial and seven warm reopens of the 64-page workload above, alternating run order. The table reports medians over 28 warm reopens per variant with process-wide managed allocation counters.

| Phase | Original time | Pooled time | Original bytes | Pooled bytes |
| --- | ---: | ---: | ---: | ---: |
| Open | 26.823 ms | 26.194 ms | 12,364,304 | 10,238,864 |
| Generation lookup | 0.016 ms | 0.014 ms | 3,520 | 3,520 |
| Page validation | 8.682 ms | 8.745 ms | 280,608 | 280,608 |

Median allocation during open fell by about 2.13 MB. The small timing differences do not establish an engine regression or a repeatable speedup. Both variants use the incremental storage layout. These warm measurements cannot establish whether the first-open difference between layouts has been eliminated.

### Default format retest

For [ReactiveDB #827](https://github.com/ChrisPulman/ReactiveDB/pull/827), we ran the [Native AOT probe](../tools/ProfileDriveCommit.cs) with four fresh databases per revision, alternating which build ran first. Each database held 64 pages of 2,048 synthetic names. The medians below use seven warm reopens per database. The probe checked the cursor, total name count and final page contents each time.

| ReactiveDB | Open | Open allocation | Generation lookup allocation | Page validation allocation |
| --- | ---: | ---: | ---: | ---: |
| `6557f656c` | 34.631 ms | 10,241,228 B | 3,520 B | 280,608 B |
| `12691021e` | 33.598 ms | 10,225,072 B | 3,520 B | 280,608 B |

This comparison covers the default format used by VeyloraRx. The upstream change targets format 3. The small difference here gives no evidence of a material change in default format allocation. Compare timings within each experiment because machine load varied between runs.

### Drive cache measurements

An earlier single-row Release .NET file-based probe generated 131,072 synthetic names in 64 pages. Each of four passes wrote a fresh ReactiveDB database and reopened it six times, checking the packed byte count. The table uses the last three passes, with allocations measured across the managed process. Reopening includes reading the stored buffers. It excludes search filter construction, directory enumeration and UI rendering.

| Format | Database bytes | Write and close | Mean reopen per pass | Allocated per reopen |
| --- | ---: | ---: | ---: | ---: |
| Raw | 11,794,588 | 43–46 ms | 16.56–18.84 ms | 29.2–37.7 MB |
| Adaptive Brotli | 2,362,656 | 73–87 ms | 22.09–23.86 ms | 14.0–14.2 MB |

Repetitive synthetic names favor compression. The saving on a real drive will depend on the paths. Repeated interactive filename lookups use already decoded pages. These measurements do not establish a speed advantage over other applications.

### Optional NTFS indexing service

The desktop runs without elevation. It uses directory enumeration and change notifications, and can skip enumeration for an unchanged local volume. The NTFS reader lives in a dependency-free runtime library shared with the diagnostic probe. The optional service is under development. No installation, service registration, privilege changes or journal changes occur on startup.

A completed scan can save the journal ID and next USN in the drive header in the same ReactiveDB transaction as its ordered packed pages. VeyloraRx takes a sample before and after enumeration. An observed gap, a changed position or a truncated scan leaves the header without a cursor. When a saved cursor exists, a warm start checks the current position before publishing its pages. Only an exact match, all pages within budget and a matching volume serial allow the worker to skip enumeration. A changed or inaccessible journal triggers a normal scan. Repair always enumerates. Rows created without a cursor retain the original warm-start behavior. Changing the cache itself can advance the journal on the system drive, so quiet data drives benefit most.

When the same journal advances, VeyloraRx can show cached names while the background scan runs. The standard-user reader requests [all change reasons](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-read_usn_journal_data_v1) and examines at most sixteen 64 KiB blocks per drive. Each [USN record](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-usn_record_v2) must report a data overwrite, extension or truncation, optionally with a close flag, for an ordinary file. It needs no filename from the journal. Directory, visibility, permission, hard-link and name changes, unknown flags, invalid record order, unavailable reads or a changing journal range all withhold these early results. The worker publishes only after checking the volume serial. The early result never advances the stored checkpoint. A fresh scan still determines what is persisted.

This check only establishes journal continuity. [Windows can delay or combine records](https://learn.microsoft.com/en-us/windows/win32/fileio/change-journal-records). It does not prove that user permissions, open file contents or the underlying media are unchanged. Use **Rebuild drive cache** after a permissions change or if results look stale. Active searches retain the independent file watchers.

Run `dotnet run -c Release --file tools/ProbeNtfs.cs -- C` to check access. The probe prints counts and Windows errors only. On this machine the standard-user journal read returned 1,023 unnamed records and volume access returned error 5. An unnamed record cannot supply a filename for a cold index.

The read-only backend captures a journal position before [MFT enumeration](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_enum_usn_data), then [replays journal changes](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_read_usn_journal) through a sampled watermark. A reset, cursor below either the first readable USN or the [lowest valid USN](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-usn_journal_data_v0), malformed record or stalled cursor invalidates the pending generation. Each record contains a file reference and parent reference. It does not supply a ready-to-display path or file contents.

The service-side reference table samples the journal position before [MFT enumeration](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-mft_enum_data_v0). It stores the full file reference, parent reference, last USN, attributes and one primary name. It replays the overlapping journal interval and ignores older or equal records already represented by the baseline. Later refreshes resume at the previous checkpoint. Directory names are resolved from parent references when a result is requested, so renaming a directory does not require rewriting every child. Candidate batches go through the caller's access checks and a final journal comparison before their staging area can be committed.

The table limits retained entries to two million and name storage to 33,554,432 UTF-16 code units. [Accumulated change reasons](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-usn_record_v2) can describe both sides of a rename. An old name alone leaves a pending move until a destination or deletion arrives. The strict refresh rejects incomplete moves, hard-link changes, invalid USN order, journal loss, cancellation and budget overflow. The publisher can retry a lost interval or incomplete name set within the request as described below. Missing, cyclic and non-directory parent chains prevent staging. The [generation builder](../src/VeyloraRx.Ntfs/NtfsIndex.Image.cs) reads the [link count](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/ns-fileapi-by_handle_file_information) from the same handle that established each file identity. It enumerates aliases only for files with multiple names. Each alias must resolve to that identity under a visible indexed directory. A changed link count, missing primary name, mismatched root or unverified journal change through the final encoding step invalidates the staged generation.

The writer borrows up to 2,048 names at a time for packing. It splits earlier if the worst-case page would exceed 16 MiB and caps the total packed payload at 48 MiB. A busy volume can invalidate repeated attempts. The desktop retains the directory scanner for service failures.

### Resuming a cancelled NTFS refresh

When a client disconnects between journal blocks, the publisher keeps the in-memory table private. It remembers the original interval start and the next native continuation only after applying an entire block. A retry checks the journal identity, retention of the original interval and the current watermark before it can use the saved position. Pending renames stay paired across the pause. Each request still verifies file access under its own identity before publishing any pages.

If cancellation occurs inside a block, a visitor may already have applied some of its records. The publisher discards that progress and starts a fresh baseline next time. The same rule applies to an interrupted MFT scan or a hard-link change. The continuation exists only in the running process. No partial checkpoint reaches ReactiveDB. A [publisher test](../tests/VeyloraRx.Ntfs.Tests/NtfsCatchUpTests.cs) interrupts the second half of a rename, reopens the previous generation and checks that the retry commits the new name and watermark with one baseline scan.

The [Native AOT reference-table benchmark](../tools/ProfileNtfsIndex.cs) generates binary records in memory. On this machine, four runs took 24.06–51.70 ms to parse and store 250,000 ten-character names. Each run allocated about 44.6 MB in total, including dictionary growth. Replaying 10,000 same-name updates took 0.46–0.86 ms with per-block bounds checks. A thousand unchanged polls took 0.03–0.08 ms. Each replay and each group of 1,000 unchanged polls allocated zero managed bytes on the measuring thread. These are synthetic table measurements and exclude volume I/O, access checks, packing and persistence.

In four additional Native AOT runs, the probe cancelled the third 64 KiB read of a second 10,000-record update. The retry started at synthetic USN 11,738 and finished at 20,100 in 0.40–0.41 ms. It allocated zero managed bytes on the measuring thread. Every run scanned the 250,000-record baseline once. Live journal latency and service restart behavior still need isolated-volume testing.

For an authorized primary name the indexer expands hard links through [FindFirstFileNameW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfilenamew) and [FindNextFileNameW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findnextfilenamew). It borrows one 32,768-character buffer per enumeration and clears it on return. Each volume-relative name goes through a caller-provided access check before staging. The verified reader accepts a trusted local drive path, volume serial and NTFS V2 file reference. It checks the input file and every returned alias separately under the current thread identity. Each [NtOpenFile](https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntopenfile) request opens one literal component relative to the previous directory handle. The reader requests listing access on every directory and attribute access on the file. It rejects reparse points, alternate streams, relative traversal, missing entries and mismatched [volume or file IDs](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/ns-fileapi-by_handle_file_information). It holds at most two traversal handles simultaneously. The result establishes name visibility at lookup time. Opening content still requires separate read access.

If a primary name fails access checks or its directory is filtered, the image builder passes only the file reference to [alternate name discovery](../src/VeyloraRx.Ntfs/NtfsAccess.Aliases.cs). It opens the [binary reference](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/nf-ntifs-ntcreatefile) under the current client token, checks the volume serial and full file ID and queries the [link entries](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_file_link_entry_information) only for files with multiple names. Each candidate must pass the indexed directory filters and a fresh handle-relative check of the parent chain, child and parent identity. Only verified paths enter the page writer. A failed reference open yields no names. An incomplete link query or malformed response invalidates the generation. The first check adds a reference open per rejected file. The table remembers only a verified count of one, never an access decision. A denied open or a different identity cannot set this flag. A journal update that stores a new entry resets the flag, and a hard-link mutation requires a new baseline. The ordinary path checks still run each time.

[Integration tests](../tests/VeyloraRx.Ntfs.Tests/NtfsAliasTests.cs) give the table a single name under a hidden directory or a temporary directory that denies the current user listing access. A real hard link outside the directory must be the only search result after reopening ReactiveDB. These tests use an injected journal and real Windows file handles. They also create an alias after two empty results and rename an alias while packing a page. Only the final name survives the journal refresh and cache reopen.

The [Native AOT alias benchmark](../tools/ProfileNtfsAliases.cs) uses 64 real repository file references and a synthetic hidden parent on an unchanged journal. Each process builds one image, then repeats 64 times. Four paired runs alternated the previous and optimized executables in A/B, B/A, A/B, B/A order. First-pass costs overlapped at 82.38–117.37 µs per file before and 82.19–114.32 µs after. Repeated checks fell from 90.02–101.45 µs to 0.84–1.00 µs per file. Both versions allocated 16,888 managed bytes per warm generation on the measuring thread. This measures the single-name fallback only. It excludes page encoding, database writes, service transport and visible searches.

For files in one directory, `NtfsAccess.VerifyBatch` accepts up to 64 literal child names and their expected file references. It opens the parent once through the ancestor chain, compares its serial and directory reference, then opens each child separately. A bit in the returned mask identifies a visible matching file. After closing the parent it reopens the entire directory path and compares the identity again. If that check fails, the whole mask is zero. No handles or access decisions are shared across calls. A child name cannot contain a separator. The check is a point-in-time observation. Changes during the batch still need journal reconciliation before publication.

The Native AOT [identity benchmark](../tools/ProfileNtfs.cs) ran 4,096 lookups per method across the same 64 system DLLs under the signed-in account. The file list, names and expected identities were prepared before timing. Each method allocated zero managed bytes on the measuring thread during each loop.

| Run | Individual checks per file | Batch checks per file | Speedup |
| --- | ---: | ---: | ---: |
| 1 | 95.33 µs | 24.64 µs | 3.87× |
| 2 | 94.33 µs | 23.38 µs | 4.03× |

These figures cover warm lookups on one machine. They exclude MFT enumeration, journal replay, database writes and UI updates. The desktop scanner continues to run without a service.

**Interleaved NTFS records**

The indexer collects up to 64 candidates at a time and checks siblings together even when other directories appear between them. A change of parent after eight or more consecutive siblings closes the window early to avoid splitting the next long run. It maps approval bits and hard-link counts back to the original slots before emitting names. This keeps capped search results in table order and keeps each primary name together with its aliases. The two pooled candidate arrays are cleared on return, including on cancellation. The indexer retains no client permissions between requests.

The [Native AOT batching benchmark](../tools/ProfileNtfsBatches.cs) feeds synthetic MFT records for 128 real files in four Windows directories and four nonexistent candidates through `VisitVerified`. It checks the exact permitted set before timing and counts approvals during 32 warm passes. Five pairs of processes alternated which executable ran first. Each measurement below covers 4,096 successful file checks under the signed-in user.

| Input order | Previous median (range) | Windowed median (range) |
| --- | ---: | ---: |
| Grouped siblings | 212.94 ms (203.71–235.35) | 217.75 ms (202.94–230.75) |
| Alternating parents | 1,496.45 ms (1,453.80–1,640.77) | 287.50 ms (282.33–645.26) |

The interleaved median improved by 5.20×. Grouped input was 2.3% slower at the median with overlapping ranges. Managed allocations on the measuring thread fell from 38,656 to 4,864 bytes in both cases. Timing excludes physical MFT enumeration, service transport, persistence and rendering. Cross-account authorization still needs testing with the installed service.

The indexer library accepts one connection per server-assigned pipe name. The [pipe access list](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights) denies network clients and grants interactive clients only data read, data write, read attributes and synchronization. The first-instance flag prevents a listener from joining an existing pipe. After connection, the server allows five seconds to read the four ASCII bytes `VRX1` and one uppercase drive letter. No SID, filename or path comes from the request.

Windows associates [pipe impersonation](https://learn.microsoft.com/en-us/windows/win32/api/namedpipeapi/nf-namedpipeapi-impersonatenamedpipeclient) with the last message read. The verifier runs synchronously under the authenticated thread token. An identification-only token cannot request a batch. The verifier must use the supplied SID to isolate staging, select a trusted local NTFS volume, enforce any narrower scope and avoid queuing work outside the callback. Exceptions from verification propagate after the runtime has checked reversion. A service host must terminate on [failure to revert](https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-reverttoself).

The client library looks up `VeyloraRxIndex` using [read-only service status](https://learn.microsoft.com/en-us/windows/win32/api/winsvc/nf-winsvc-queryservicestatusex). It requires a running, dedicated service process in session zero. A synchronization handle keeps the original process available for termination checks. Installation must permit status queries and synchronization for eligible clients. Missing access or an unavailable service leaves the directory scanner responsible for indexing.

The public discovery connection grants identification only. The client checks the [pipe server process](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeserverprocessid), [session](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeserversessionid), service registration and original process liveness on the connected handle. The server creates a single private pipe before advertising its 16-byte identifier. After reading that identifier the client repeats its checks before connecting with impersonation rights. It checks the private server again before writing the drive request. The server compares the two client process IDs before reading the request and verifying its token. A single result byte indicates acceptance after reversion. The verification-only endpoint stops there.

**Client lifetime and deadlines**

The desktop holds the identification-only discovery connection until it finishes reading the reply. An outstanding one-byte read on that connection lets the server cancel work when a desktop exits, a drive refresh is superseded or the client disconnects. Any data sent back on that connection violates the protocol. The server cancels and awaits the read before releasing the session. The private pipe has a single request reader, preserving the Windows identity associated with the request.

Discovery and request delivery have a five-second deadline. Once the drive request is complete, a page request gets up to 60 seconds for inventory and authorization. The acknowledgement starts a separate five-second transfer budget. A shorter caller lifetime still wins. This gives large volumes time to finish, but a connected, unresponsive service can delay local fallback for that drive. A missing service still bypasses the wait. Cancellation is cooperative and cannot interrupt an individual synchronous filesystem call.

The page endpoint uses its own discovery identifier and the same owner checks. The builder must prepare a complete generation under the requesting identity. After reversion, the sender writes the accepted byte followed by a `VRP1` header containing the volume serial, journal ID, next USN and page count. The receiver reads each length-prefixed packed page directly into its final byte array and requires a final `DONE` marker. The limits are 4,096 pages, 16 MiB per page and 48 MiB total, further restricted by the desktop's remaining per-drive budget. No partially received page set is eligible for search or persistence.

A write to an existing document can finish while the service checks permissions or packs the last page. At each boundary, the worker can advance the staged filename checkpoint across up to 16 journal blocks of regular data writes. It requires a privileged journal read, a matching primary file reference, parent and exact name for every record, and a stable final journal sample. A reset, missing record block, alias mismatch, rename, access change or unexpected attribute invalidates the image. The reusable table retains its original checkpoint for normal replay. Unprivileged reads remain provisional. This optimization applies only to filenames. File contents and metadata still require fresh reads.

[NtfsPublisher](../src/VeyloraRx.Ntfs/NtfsPublisher.cs) binds a configured drive, volume serial, root reference and service-owned feed. For each authenticated request the host must select a permitted publisher by account and drive. A busy or mismatched volume declines immediately. The publisher refreshes its raw reference table, then checks access and packs a new image synchronously under the client token. If staging fails and the same journal advanced, it discards the first image, replays changes and authorizes everything again once. A second failure propagates to the host. The reusable table holds no client-specific approval decisions or packed images.

Before packing and again after confirming the journal cursor, the index checks that the drive letter still maps to the expected volume serial and root file reference. Loss or reassignment at either check rejects the staged image. Cancellation during the final journal position read leaves the replay range available for retry. A stack-only reader validates records directly in the response buffer and stops at the first change that invalidates the generation. Invalid response lengths are rejected before slicing the buffer.

A [journal read can lose its starting entry](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-read_usn_journal_data_v0) after a successful position check. The reader treats [Windows error 1181](https://learn.microsoft.com/en-us/windows/win32/debug/system-error-codes--1000-1299-) from that operation as a lost interval. A provisional search withholds the early results. The publisher can rebuild a warm table. The handler covers only the native journal read, so MFT errors, permission failures and exceptions from record consumers still propagate.

Journal replay checks each record against the start and exclusive continuation of its own block before applying it. USNs must increase strictly within the block. A later block cannot legitimize an earlier record outside those bounds. MFT enumeration has a file-reference continuation and does not impose journal ordering.

Before staging, the publisher checks the saved position against the journal range. After reading changes it checks again for a reset, a lost interval or a continuation beyond the current head. If a rename has only its old name at the sampled boundary, the publisher reads one more interval. When a warm table loses continuity, a hard link changes or a rename remains incomplete, it discards the table and attempts one fresh MFT scan in the same refresh. A failed rebuild, malformed record or cancellation stops publication. Cancellation before the publisher starts work preserves the previous table.

[Recovery tests](../tests/VeyloraRx.Ntfs.Tests/NtfsCatchUpTests.cs) rename a temporary file and inject synthetic journal records. A split rename uses one baseline in total. A reset, wrap, native entry loss, hard-link change or missing new name needs two. The tests reopen ReactiveDB after each publication and check the exact filename and cursor. They also invalidate the journal during a cold scan and verify that it stops after one baseline. These tests do not force a physical journal wrap.

The integration test uses real local file references and a private pipe in the test session. A synthetic journal update marks one file hidden during packing. Only the remaining file survives the second pass and the test commits the received generation to a temporary ReactiveDB cache, reopens it and checks the watermark and search results. Service installation, cross-session validation and incremental transmission of changed pages remain outstanding.

The background catalog tries the page endpoint on a normal refresh of an unverified drive with a local journal checkpoint and a persistent cache. It checks the returned serial and journal ID, rejects a checkpoint older than the local preflight sample, validates every packed path under the expected root and rejects a partial set. The local journal must match the returned checkpoint before and after decoding. The first check skips stale transfers before allocating decoded pages. The second catches changes during validation. Cached generations with a checkpoint also require the journal sample to stay stable across decoding, including data-only previews. A changed sample discards those pages before publication. The decoder fills a single page array for a complete generation. The existing volume recheck and single ReactiveDB drive write apply to accepted results. Service absence, timeout, broken connections, invalid data and failed checkpoint checks fall back to local enumeration. A traversal gap reports **Partial index** and clears the checkpoint so the next refresh can retry. Watcher repair bypasses the service. Cancelling the refresh stops work.

The [session probe](../tools/ProbeNtfsSession.cs) runs both ends in one process. The [peer probe](../tools/ProbeNtfsPeer.cs) uses a separate Native AOT child process as the known peer in the current session. These probes do not establish trust in an installed service or protect against a compromised administrator. Deployment still requires service installation, qualification of file-ID opens across sign-ins and on restricted volumes and reconciliation of concurrent renames and access changes before publication. A failed read or cancellation invalidates the staged generation. The desktop retains its directory scanner.

Run `dotnet run tools/ProbeNtfs.cs -- --links C:\Windows\System32\kernel32.dll` to count links under the current account without printing names. Counts vary by installation. The probe counts only names that resolve to the same file through listable directories. It makes no access decision for another user.

The service design requires separate installation consent. Bind each response to the authenticated local client and verify directory visibility under the requesting identity before returning any names. Keep privileged raw records outside the user's cache. Resolve hard links and directory renames before publishing pages. The service must provide a complete, authorized generation for the atomic cache write. If a service is absent, disconnected or cannot prove continuity, retain the ordinary scanner and live file notifications. Shell recovery must remain independent of indexing.

## Threading and recovery

- The index worker watches roots, validates cached page boundaries and canonical paths, scans metadata and replaces a changed root in a single database transaction. Page changes trigger a checkpoint on disposal. [Cursor-only updates](#cursor-only-commits) use periodic compaction. A write is skipped only when the stored cursor, page count and all packed bytes match the fresh inventory. If a smaller per-drive budget admits only a prefix, an older suffix cannot return on the next larger warm start after successful replacement. Repair compares against the stored buffers directly without constructing search pages from the prior inventory. ReactiveDB still reads the database when opening it.
- ReactiveDB supplies a keyed root snapshot. The ranking worker queries published packed pages directly. It checks in-memory group masks before exact matching and creates full paths for hits. The host uses 2,048 names per page. Empty queries and pages below 256 names use a linear scan.
- The recursive watcher coalesces bursts for 75 ms and takes up to 128 queued changes per batch. A directory change may enumerate additional files with cancellation. It retains up to 8,192 paths or 8 MiB of UTF-16 path data. Overflow invalidates the snapshot for search and requests one repair scan. Recent changes are held in memory until a scan persists a complete replacement.
- Each active search borrows its own result list, filename list and duplicate tracker. The catalogue lock protects snapshot capture and buffer checkout or return. It is released before scanning, reading file contents or running callbacks. The watcher still synchronizes access to pending changes in short batches. Filename and metadata queries share the same packed pages and ReactiveDB cache.
- A search copies its results before releasing its buffers. Completion, cancellation and errors clear the temporary file references. The catalogue keeps up to four idle buffer sets for reuse. Additional simultaneous searches can proceed with temporary buffers. This limit applies only to idle buffers.
- Published index changes refresh all active drive searches. A normal folder uses a separate directory watch for current metadata and can be opened with the database offline. The folder and ranking workers process the latest request. Results travel through the Win32 message queue. The window thread checks the request generation before replacing rows. An edit cannot launch a stale file while the new result set is pending. The UI can accept another request while an operating system call finishes.
- File operations run on a worker. Completion invalidates the active directory and errors are posted to the shell. Closing Files cancels its directory watch. A shell exit requests cancellation. Recovery of the Windows taskbar and Explorer is independent of cache availability.
