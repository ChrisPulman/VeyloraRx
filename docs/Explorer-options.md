# Windows 11 File Explorer options

[VeyloraRx File Explorer](Files.md) · [Remaining work](Backlog.md)

A read-only inspection of Windows 11 File Explorer on 31 December 2026 used a local project folder, a Markdown file and a subfolder. The inspection opened menus without executing file commands or changing preferences. Menus vary by location, selection, installed software and Windows build.

| Surface | Observed Windows options | VeyloraRx preview |
| --- | --- | --- |
| View | Extra large, large, medium and small icons, list, details, tiles, content | Standalone **View** cycles through Details, Compact, Content, List and Tiles. [Keyboard shortcuts](Files.md#view-shortcuts) select four views directly. Use Windows Explorer for icon grids and multi-column layouts. |
| Panes | Navigation, details, preview | Places and a responsive details pane with application icons. Content previews remain in Windows Explorer. |
| Show | Compact view, item check boxes, file name extensions, hidden items | Standalone windows offer **Item check boxes** beside **View**. Density and hidden items are selectable. Extensions are shown. |
| Sort | Name, date modified, type, more, ascending, descending | Click name, date modified, type or size. Click again to reverse. In compact Files, choose the same sort field again in View. |
| Group by | Name, date modified, type, size, date created, authors, tags, title | Use Windows Explorer for groups and additional properties. |
| New | Folder, shortcut, bitmap, text, compressed folder and registered templates | New folders, empty text documents and [ZIP archives](Files.md#zip-archives) in both file surfaces. Windows Explorer supplies the other templates. |
| More | Undo, pin to Quick access, select all, select none, invert selection, properties, options | Select all, clear or invert visible results in both views. The folder context menu also selects files only, folders only or items of the same type. [Sorting, refreshing and background folder updates](Files.md#selection-during-folder-updates) preserve surviving selections. Properties for a single item or up to 1,024 items in one folder. Windows Explorer supplies the other commands. |
| File | Open, open with, cut, copy, rename, share, delete, copy as path, compress, add to favourites, properties, extensions and menu customization | Use the [file context menu](Files.md#file-context-menu) to open through the registered app, show one item's containing folder in a new VeyloraRx window, choose **Open with…** for one file, show Windows Properties, copy paths as text, compress to ZIP, copy files, move multiple items on one volume or rename one item. Use Windows Explorer for other commands. |
| Folder | Open here, in a new tab or window, cut, copy, rename, delete, copy as path, compress, pin to Quick access or Start, properties and extensions | Right-click to browse in place, cut, copy, rename, compress or view Windows Properties. Use the context menu to open up to eight folders in a new window or add them to an existing window with enough free tabs. Copy selected paths as text, compress to ZIP, copy ordinary folder trees, move or rename a folder. Use Windows Explorer for links and provider-managed trees. |
| Clipboard | Copy, cut and paste | [Copy files to the Windows clipboard](Files.md#copy-files-to-windows) from either list. [Copy from Windows](Files.md#copy-files-from-windows) with **Ctrl+Shift+V**. **Ctrl+V** prefers a staged VeyloraRx transfer. External imports leave the originals in place. |
| Drag and drop | Copy into a folder, move, link and drag out | Drop physical files or folders onto a folder row in a standalone window to copy into that subfolder. A file row or the background targets the open folder. Use Windows Explorer for moves, links, outbound dragging and virtual attachments. |
| Background | View, sort, group, refresh, undo, new, properties and app extensions | Right-click the background to refresh the list or create a folder. Use the column headers or View menu to sort. |

For **Network** and **Recycle Bin**, use the sidebar or compact **Actions** menu. The standalone address bar accepts the [registered Windows folders](Windows-access.md) by their exact `shell:` names, ignoring case. Additional arguments are rejected.

From a window choose **Windows Explorer**. From the launcher use **Actions → Open in Windows File Explorer**. Both commands [forward the selection](Files.md#show-the-selection-in-windows-explorer) when all selected entries share one parent. Otherwise they open the location in the Windows shell with its installed extensions. The system shell determines command availability for each selection.
