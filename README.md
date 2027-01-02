<picture>
  <source media="(prefers-color-scheme: dark)" srcset="branding/hero-dark.svg">
  <img src="branding/hero-light.svg" width="100%" alt="VeyloraRx — A native desktop shell for Windows">
</picture>

# VeyloraRx

**Find a file, switch windows and arrange your desktop from one search box on Windows 11.** Press **Ctrl+Alt+Space** wherever you’re working. Type an app name to open it, `@ report` to return to an open document or `/report` to find a file when you’ve forgotten where you saved it.

VeyloraRx adds a launcher, dock and tabbed file manager to Windows. You can keep the familiar Windows taskbar, try a different desktop style or put the controls on the screen you’re using. Explorer keeps running, and your Windows sign-in shell stays unchanged.

[Get the preview](#get-the-preview) · [Everyday shortcuts](#everyday-use) · [File Explorer](#browse-and-search-files) · [Desktop styles](#choose-a-desktop-style) · [Return to Windows](#getting-back-to-windows)

<p>
  <img src="docs/Launcher.png" width="49%" alt="Launcher showing Windows controls and a preview of the selected action">
  <img src="docs/Layouts.png" width="49%" alt="Layout picker showing a grid arrangement and monitor options">
</p>

## Get the preview

**Windows 11 x64 · Portable ZIP · Unsigned preview**

The launcher, dock, file manager and recovery controls are available together in the portable preview. [Windows verification](https://github.com/ChrisPulman/VeyloraRx/actions/runs/53288689420) confirmed that the Windows taskbar returned after a simulated desktop stall on one monitor. Testing across physical monitors, Windows sign-ins and live cloud accounts is still in progress.

Use a disposable Windows 11 virtual machine with a checkpoint and a standard user account for this preview. Leave Windows protection on. You don’t need to install a separate .NET runtime.

1. Sign in to GitHub and open a successful [Windows verification run](https://github.com/ChrisPulman/VeyloraRx/actions/workflows/verify.yml) for a change you trust. Under **Artifacts**, download **VeyloraRx-win-x64.zip**. Builds expire after seven days.
2. [Check the ZIP’s SHA-256](docs/Alpha-Testing.md#check-the-build) against the build log. Stop if it differs or Windows reports a security warning.
3. Extract the ZIP to a new folder. Open the folder in File Explorer, type `cmd` in the address bar and press **Enter**.
4. Start alongside Windows with the taskbar visible.

```cmd
VeyloraRx.exe --safe
```

**Double-clicking VeyloraRx.exe requests taskbar takeover.** In this mode, VeyloraRx temporarily hides the Windows taskbar after its recovery guard is ready. Keep [the recovery steps](#getting-back-to-windows) handy before trying it. To change builds, quit the running copy and check that the taskbar is visible first.

## Everyday use

Press **Ctrl+Alt+Space** or click **VeyloraRx Search**. Use the arrow keys to choose a result, then press **Enter** or double-click. **Esc** clears the search, then closes the panel.

| What you want to do | Type in the launcher |
| --- | --- |
| Open an installed app | `calculator` |
| Switch to a window by title | `@ report` |
| Find files across connected drives | `/invoice` |
| Find a Windows control | `, bluetooth` |
| Copy the result of a calculation | `= (6+2)*5` |
| Find a VeyloraRx command | `> settings` |
| Look up a keyboard shortcut | `? duplicate tab` |
| Start a 15-minute timer | `timer 15 Break` |

**Keep favourites close.** Select an app and press **Ctrl+P** to pin it to the dock. In **Pinned apps**, use **Ctrl+Up** or **Ctrl+Down** to move it. A number on a running app groups its windows on that display. Select the group to pick a window.

**Find a Windows feature.** Open **Windows shortcuts and settings** and search for a name like *Task View*, *Sound output* or *Device Manager*. You can also type a shortcut such as `Win+Space` to see what it does. [Browse Windows actions](docs/Windows-access.md).

## Browse and search files

Choose **VeyloraRx File Explorer** in the launcher for a quick look at a folder. Select **Window** to keep that folder open while you work. Press **Ctrl+T** for a new tab or **Ctrl+N** for another window.

![VeyloraRx File Explorer showing application icons, tabs and selection details](docs/FileExplorer.png)

- **Browse** with **Ctrl+L** to enter a path. Press **Ctrl+Shift+1** for extra large icons or **Ctrl+Shift+6** for [Details](docs/Files.md#view-shortcuts). Click a column to sort, or select files and choose **ZIP** to create an archive.
- **Search one folder** with **Ctrl+F**. Try `*.pdf` or `ext:txt content:"project plan"` to look inside text files.
- **Search across drives** from **This PC** or type `/ext:md content:"release notes"` in the launcher. The first drive search starts a background scan. All windows share the index, so you can keep browsing while results arrive.
- **Check sync status** for available OneDrive accounts, synced libraries and Work Folders. [Status icons](docs/Files.md#onedrive-and-work-folders) indicate availability, pending transfers and errors. Press **F5** after an account change.
- **Choose Windows Explorer** for the full Windows context menu, shell extensions and provider-specific cloud actions.

The index saves names and paths locally, including entries from disconnected drives. File contents are read on demand and stay out of the index. Narrow text searches by extension or path for quicker results. Turn off **Settings → Save drive cache on disk** for memory-only indexing. Existing cache files remain on disk. [Search filters, limits and privacy](docs/Files.md#search-metadata-and-text).

## Choose a desktop style

Type `#` in the launcher or open **Settings → Appearance and themes**. Choose a preset with the mouse or press **Enter** on the highlighted style.

<a href="docs/Appearance.md">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/ThemeGalleryDark.png">
    <img src="docs/ThemeGalleryLight.png" alt="VeyloraRx theme gallery with Windows, macOS, Plasma and original choices">
  </picture>
</a>

| Style | What changes |
| --- | --- |
| VeyloraRx | A full-width dock with labels and grouped controls |
| Windows 11 | A centred or left-aligned taskbar with a choice of search box or icon |
| macOS 27 | A continuous top strip and floating dock with larger icons |
| Fedora 45 KDE Plasma | A floating panel with applications on the left and system controls on the right |

Choose **Light** or **Dark**, or select **Automatic** to follow the Windows app colour preference. The style applies to VeyloraRx across your displays. Your wallpaper, Windows theme and other apps stay as they are. [Compare styles](docs/Appearance.md).

## Displays, desktops and layouts

- **Snap one window.** Type `@`, highlight a window and press **Ctrl+S**. Choose a half, third, quarter or the entire work area. Press **Enter** to place it.
- **Arrange a workspace.** Open **Layout** on the monitor you want to organise. Choose **Grid**, **Columns** or **Rows** for visible windows on the current desktop. **Undo last arrangement** restores eligible windows.
- **Choose where the dock appears.** Select **All** for every display, **Primary** for the main screen or **Active** to follow the foreground window. Enable **Auto-hide dock** to reclaim space.
- **Change desktops.** Use Windows **Task View** or search for **New virtual desktop**, **Previous desktop** or **Next desktop**.

## Calendar and appointment picker

Click the clock to open **Calendar**. Type `+ Team review tomorrow 09:00 weekly` to schedule a meeting or `+ Water plants daily` for a recurring task. Review the draft and select **Add**. **Show all plans** brings back undated tasks and timers.

### Appointment time zones

While drafting an appointment, select **Choose time zone**, or append a Windows zone ID such as `tz:UTC`. A weekly meeting keeps its time in that zone. [Calendar navigation and daylight saving](docs/Desktop-guide.md#calendar-and-appointment-picker).

## Clipboard and performance

[Clipboard history](docs/Clipboard-privacy.md) is opt-in. Once enabled, type `; text` to find a previous clip. Eligible text stays in memory and clears when the Windows session changes.

Open **Performance and battery** to check recent CPU and memory use and the current power status. Sampling pauses when no status panel is visible.

## Getting back to Windows

| Situation | What to do |
| --- | --- |
| You need the original tray, jump lists or notifications | Select **Show Windows controls**. They stay available until you select **Resume VeyloraRx**. |
| You’re finished | Search for **Quit VeyloraRx** and check that the Windows taskbar is visible. |
| The desktop is unresponsive during takeover | Press **Ctrl+Shift+F11** to ask the independent guard to restore Windows controls. |
| The taskbar is still missing | Press **Ctrl+Shift+Esc** for Task Manager. Select **Run new task**, enter `"C:\Tools\VeyloraRx\VeyloraRx.exe" --restore` using your actual folder, and press **Enter**. |
| Explorer itself is missing | In **Run new task**, enter `%WINDIR%\explorer.exe`. |

Recovery is best effort. [First-session checks and rollback](docs/Alpha-Testing.md) cover what to do if Windows stops responding.

## Learn more

[Desktop shortcuts and command line](docs/Desktop-guide.md) · [Files and connected drives](docs/Files.md) · [Windows controls](docs/Windows-access.md) · [Report an issue](https://github.com/ChrisPulman/VeyloraRx/issues)

[Build from source](docs/Building.md) · [Verification](docs/Verification.md) · [Design](DESIGN.md) · [Feature inventory](docs/Feature-inventory.md) · [Roadmap](docs/Backlog.md) · [Brand assets](branding/README.md) · [License](LICENSE)
