# Windows access and recovery

**Status:** This is a target access and recovery qualification matrix. Its F/W/P/R/G entries describe required routes, not passed tests. The current shell has native HWNDs and GDI owner drawing, local tools and native Windows handoffs; full mirroring and direct device providers remain goals. Default launch requests guarded takeover. Use `--safe` for coexistence, Ctrl+Shift+F11 to reveal Windows, and `VeyloraRx.exe --restore` for emergency recovery independent of the main UI.

[Design specification](../DESIGN.md) · [Feature inventory](Feature-inventory.md) · [Remaining work](Backlog.md)

**Release invariant.** On each supported Windows 11 build, every feature the signed-in user can access on the stock desktop must remain reachable from VeyloraRx. Windows policy, privileges, optional components, hardware, account and edition still apply. A link to Settings does not substitute for a specific tray action, original notification reply, jump list or desktop switcher. Those require access to the real control.

## Find a Windows command

Run `VeyloraRxCtl destinations` without a running shell to list the 239 registered direct routes. Each line gives the command followed by a tab and the Windows title. To open a result with the shell running, pass just the command before the tab to `VeyloraRxCtl`.

| Find | Command |
| --- | --- |
| All 20 Explorer locations | `VeyloraRxCtl destinations folder` |
| Matching Control Panel entries | `VeyloraRxCtl destinations panel folder` |
| Windows Settings pages related to displays | `VeyloraRxCtl destinations settings-page display` |
| Native management tools | `VeyloraRxCtl destinations tool` |
| A title across every category | `VeyloraRxCtl destinations File Explorer Options` |

The optional first word selects a category. Remaining words form a case-insensitive substring filter on the title, control ID or registered target. For example, the Control Panel search returns `panel folder-options` for File Explorer Options. Append `--json` for the standard response envelope with the list in `result`. No matches yield an empty result. Filters use the same 1,024-character input limit as the access command.

The list describes what this build can request. Windows edition, device support and local policy determine availability. For keyboard actions and interactive controls, use `VeyloraRxCtl access` in a running session.

### Find VeyloraRx shortcuts

Press **Ctrl+Alt+Space** and type `?` to browse the guide. Keep typing to filter by action or key. The **Search help** panel accepts the same filter without the question mark. Try `? duplicate tab`, `? snap` or `? Ctrl+Up`.

Choose a contextual shortcut to open its view. For example, choosing **Duplicate tab** opens a file window where you can press **Ctrl+Shift+K**. Choosing a snap shortcut opens the window list so you can select the target. The **Show Windows controls** row reveals the native taskbar directly.

| Context | Shortcut | Action |
| --- | --- | --- |
| Selected window | Ctrl+Up | Maximize |
| Pinned apps | Ctrl+Up | Move the selected pin earlier |
| File list | Ctrl+Shift+C | Copy selected paths |
| Separate file window | Ctrl+Shift+6 | Switch to Details |

With the desktop running, `VeyloraRxCtl keys` lists the guide's keyboard actions. Add a case-insensitive substring to narrow the list, such as `VeyloraRxCtl keys duplicate tab --json`. Reading the list leaves the current panel, files and selection unchanged. The separate `shortcuts` command below lists Windows actions offline.

### Find and preview a keyboard action

Run `VeyloraRxCtl shortcuts` offline. Each line contains a preview command, the displayed chord or **Media key**, and the action title, separated by tabs. The optional filter matches title, ID, target or chord with the same spacing rules as Windows access. Append `--json` to read the lines from the response's `result` field.

| Task | Command |
| --- | --- |
| Find keyboard layout switches | `VeyloraRxCtl shortcuts Space` |
| Find Task Manager by chord | `VeyloraRxCtl shortcuts Ctrl+Shift+Esc` |
| Preview Task Manager in a running shell | `VeyloraRxCtl access id:task-manager` |
| Preview the first pinned app's jump list | `VeyloraRxCtl access id:jump-list-1` |

Copy the first field after `VeyloraRxCtl` to preview a single action. The `id:` filter in Windows access uses the exact case-sensitive catalogue ID, so `jump-list-1` cannot also select `jump-list-10`. An unknown ID shows no actions. Select the row to activate it or press Escape to cancel. Listing and previewing never send keys.

## Current launch routes

Select **Windows shortcuts and settings** in the launcher or open it with `VeyloraRxCtl access`. The optional argument filters titles, IDs, target names and keyboard shortcuts. Type `Win+Ctrl+Enter`, `Win +Ctrl+ Enter` or `Win + Ctrl + Enter` to find Narrator. Search for a complete key name such as `Esc` or `Print Screen` to find shortcuts that use it. A filter never executes a control. Select a row to invoke it.

| Try this filter | Windows destination |
| --- | --- |
| `Ctrl+Shift+Esc`, `Win+Space` | Task Manager or the next keyboard layout |
| `shell:` | [Explorer destinations](#explorer-destinations) and Control Panel |
| `start`, `run`, `search` | Start menu, Run dialog or Windows Search |
| `quick-settings`, `notification-center`, `tray-focus` | Quick Settings, notifications or the original notification area |
| `task-view`, `snap-layouts`, `task-manager` | Desktop and window management |
| `native-clipboard`, `emoji`, `dictation` | Native clipboard, emoji and voice entry |
| `cast`, `projection`, `accessibility` | Casting, projection and accessibility |
| `recovery`, `security`, `privacy` | Windows recovery, Security and privacy controls |
| `easeofaccess-narrator`, `easeofaccess-keyboard`, `easeofaccess-highcontrast` | Narrator, keyboard accessibility or contrast themes |
| `disksandvolumes`, `storagepolicies`, `storagerecommendations` | Disks and volumes, Storage Sense or cleanup recommendations |
| `deviceencryption`, `findmydevice`, `sync` | Device encryption, Find my device or backup preferences |
| `privacy-voiceactivation`, `privacy-broadfilesystemaccess` | Voice activation or file system privacy |
| `windowsupdate-history`, `windowsupdate-options` | Update history or advanced update options |

The catalogue includes 339 actions. VeyloraRx uses application icons where available and [Segoe Fluent Icons](https://learn.microsoft.com/en-us/windows/apps/design/style/segoe-fluent-icons-font) for the remaining commands. The [accessibility results](Accessibility.png) show the distinct symbols for this group.

Windows resolves the [documented Settings destinations](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings) according to operating system version, policy and device capabilities. Shortcuts beginning with the Windows key release VeyloraRx takeover first. Start and tray behaviour remains subject to the OS and its policies. Volume and media keys leave takeover unchanged. A held modifier prevents a synthetic chord. **Show Windows controls** remains the fallback for direct interaction, including tray overflow and original notification actions. These routes still require the matrix checks below.

## Control Panel items

In **Windows shortcuts and settings**, search for `panel:` to see the 28 registered items. Choose an item or use `VeyloraRxCtl panel <id>`. For example, `VeyloraRxCtl panel indexing-options` opens Windows Indexing Options. This manages Windows Search. VeyloraRx keeps its own [drive index](Files.md).

| ID | Windows destination |
| --- | --- |
| `folder-options` | File Explorer Options |
| `indexing-options` | Indexing Options |
| `credential-manager` | Credential Manager |
| `file-history` | File History |
| `power-options` | Power Options |
| `programs-features` | Programs and Features |
| `network-sharing` | Network and Sharing Center |
| `internet-options` | Internet Options |
| `date-time` | Date and Time |
| `region` | Region |
| `keyboard` | Keyboard Properties |
| `mouse` | Mouse Properties |
| `color-management` | Color Management |
| `autoplay` | AutoPlay |
| `bitlocker` | BitLocker Drive Encryption |
| `ease-of-access` | Ease of Access Center |
| `recovery` | Recovery tools |
| `sound` | Sound properties |
| `storage-spaces` | Storage Spaces |
| `sync-center` | Sync Center |
| `security-maintenance` | Security and Maintenance |
| `firewall` | Windows Defender Firewall |
| `user-accounts` | User Accounts |
| `remote-apps` | RemoteApp and Desktop Connections |
| `mobility` | Windows Mobility Center |
| `pen-touch` | Pen and Touch |
| `tablet-pc` | Tablet PC Settings |
| `phone-modem` | Phone and Modem |

For the classic Sound dialog, type `panel-sound` in **Windows shortcuts and settings** or run `VeyloraRxCtl panel sound`. For the Windows Settings page, use `VeyloraRxCtl settings-page sound`. The same distinction applies to `recovery`. Opening Recovery tools leaves the choice of recovery action to you.

The [registered Windows names and shell icon identifiers](https://learn.microsoft.com/en-us/windows/win32/shell/controlpanel-canonical-names) include hardware-dependent items. Pen and Touch, Tablet PC Settings and Mobility Center may be unavailable on your PC.

VeyloraRx launches the system copy of [control.exe with a registered name](https://learn.microsoft.com/en-us/windows/win32/shell/executing-control-panel-items). The client accepts only a single short ID. Windows decides whether the destination is available, redirected or restricted by policy. A `handed_off` response confirms that Windows accepted the request. It does not confirm that the panel appeared.

## Default output controls

Open Control centre and search for **volume**. Choose **Mute output**, **Unmute output**, **Volume down** or **Volume up**. Each step uses the device's own increment. The three rows show the level Windows reports. While a request is pending, wait for confirmation before making another adjustment. If access is denied or playback is unavailable, activate a row to open Windows Sound settings. Sound and Volume mixer remain searchable independently.

### Default microphone controls

Search Control centre for **microphone** and select **Microphone controls**. This switches the live rows to the Windows default multimedia input. Select **Mute microphone**, **Unmute microphone**, **Microphone volume down** or **Microphone volume up** to change that endpoint. Changes can affect other apps. A conferencing app using a different device or its own mute setting can behave differently. The controls read volume and mute state without opening a recording stream.

Select **Output controls** to return to playback. Reopening Control centre also starts with playback. Only the selected endpoint has a live subscription. If the device becomes unavailable, activate a row to open Windows Sound settings. **Microphone privacy** and **Default microphone properties** remain searchable separately.

A background thread subscribes to [Core Audio notifications](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolumecallback). Callbacks wake the worker and repeated changes share one pending desktop update. While the panel is open the worker also checks the default multimedia endpoint every two seconds. A request for a previous device is discarded when the worker detects a switch. Closing the panel invalidates queued actions and readings, releases the subscription and suspends polling. A native call already in progress can finish. Shutdown restores Windows access before stopping observation.

Automated write tests use simulated devices. For hardware validation, check external mute changes, unplug the default device and verify that replacement input and output devices receive no stale commands. Use the Windows mixer for per-app levels.

## Direct Settings pages

Run `VeyloraRxCtl settings-page taskbar` to open Windows taskbar preferences. For a structured reply, use `VeyloraRxCtl settings-page network-wifi --json`. A `handed_off` response means Windows accepted the request. Edition, device support and policy determine which controls appear.

The command accepts one exact, lower-case [catalogue ID](../src/VeyloraRx.Controls/SystemControls.cs) registered with an `ms-settings:` target. Raw URIs, arguments, keyboard commands, folders and Control Panel items are rejected. Use `VeyloraRxCtl settings` for VeyloraRx preferences. Use `VeyloraRxCtl access ms-settings:` to browse Windows pages without launching one. The filters below include partial matches. Only complete identifiers work with `settings-page`.

Type a filter in **Windows shortcuts and settings** or prefix it with a comma in the launcher to search only Windows controls. For example, `,sound-defaultinputproperties` finds the default microphone properties. From a terminal, `VeyloraRxCtl access "optional updates"` shows the matching row. Select it to open the Windows page. These filters cannot supply arbitrary launch arguments.

| Filter | Destination |
| --- | --- |
| `display-advanced` | Display refresh rate, per-app graphics and default graphics |
| `sound-devices`, `sound-defaultinputproperties`, `sound-defaultoutputproperties` | Audio device list, default microphone and speaker properties |
| `quietmoments`, `quiethours` | Do not disturb schedule, presentations, games and focus settings |
| `energyrecommendations`, `batterysaver` | Energy recommendations, battery saver and app usage |
| `network-advancedsettings`, `network-wifisettings`, `network-cellular` | Adapter settings, saved Wi-Fi networks and cellular service |
| `personalization-start`, `themes`, `personalization-lighting` | Start menu and folders, themes and dynamic lighting |
| `workplace`, `otherusers`, `assignedaccess` | Work or school accounts, other users and kiosk setup |
| `privacy-` | App access to folders, screen captures, contacts, calls, notifications and other data |
| `search-permissions`, `search-moredetails` | Windows Search permissions and indexing settings |
| `windowsupdate-`, `delivery-optimization` | Active hours, optional updates, restart options and update bandwidth |
| `activation`, `developers` | Activation and developer settings |
| `connecteddevices`, `deviceusage`, `wheel`, `presence` | Connected devices, device usage, Surface Dial and presence sensing |
| `personalization-textinput-copilot-hardwarekey` | Choose what the Copilot key opens |
| `signinoptions-dynamiclock`, `workplace-provisioning` | Dynamic Lock and workplace provisioning packages |
| `privacy-general`, `windowsdefender`, `windowsinsider` | General privacy options, Windows Security settings and Windows Insider Program |
| `gaming-fullscreen` | Xbox full-screen mode |
| `regionlanguage-` | Japanese, Korean and Chinese input method settings, including Pinyin key assignments and custom phrases |

Type `,Pinyin` to see the Pinyin pages. To open key assignments directly, run `VeyloraRxCtl settings-page regionlanguage-chsime-pinyin-keyconfig`. To browse input methods without launching Windows Settings, run `VeyloraRxCtl destinations settings-page regionlanguage-`. The [Windows Settings URI reference](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings) describes prerequisites. For example, an IME must be installed, the wheel page needs a paired Surface Dial and the Insider page depends on enrolment.

**Power and system tools** brings together battery usage, energy recommendations, Control Panel power options, Windows Update, restart options, Windows Security and Recovery. Type `battery` to narrow the list. Selecting **Windows Update restart options** opens the Windows page without scheduling a restart. **Power user menu** reveals Windows before sending **Win+X**.

Opening a page leaves the decision to change a setting with the user. Windows may redirect or omit a page on some builds or devices. Tests verify the registered URI and handoff with a recording adapter. The live destination still needs the build and device checks below.

## Native taskbar and quick actions

Type a phrase or chord in the launcher or Windows access panel. For example, `VeyloraRxCtl access "jump list"` shows the available positions. Activating a row reveals Windows before sending the [Windows shortcut](https://support.microsoft.com/en-us/windows/keyboard-shortcuts-in-windows-dcc61a57-8ff0-cffe-9796-cb9706c75eec). The Resume window is shown without requesting activation. On failure the shell records a local alert and leaves the panel closed. Resume explicitly to see the alert.

For a desktop action, run `VeyloraRxCtl access "Win+M"` and select **Minimize all windows**. Use `Win+Shift+M` to restore minimized windows. To open the Windows file manager at its configured start page, search for `Win+E`. The **Desktop** folder and VeyloraRx File Explorer remain separate destinations. Searching for a shortcut previews it without sending keys.

Use Windows taskbar order for the numbered actions. Positions 1 to 9 use the matching number key. Position 10 uses **0**. For example, `VeyloraRxCtl access "Win+Shift+0"` previews the new-instance command for position 10. Empty positions can do nothing. VeyloraRx dock pins have their own order. Windows and the target application determine whether multiple instances are supported.

| Search by ID | Shortcut | Windows action |
| --- | --- | --- |
| `show-desktop` | Win+D | Show or hide the Windows desktop. |
| `minimize-all` | Win+M | Minimize all windows. |
| `restore-minimized` | Win+Shift+M | Restore minimized windows. |
| `file-explorer` | Win+E | Open Windows File Explorer. |
| `taskbar-focus` | Win+T | Focus taskbar applications. Repeat the physical shortcut to cycle through them. |
| `jump-list-1` through `jump-list-10` | Win+Alt+number | Show the pinned app's jump list. |
| `taskbar-open-1` through `taskbar-open-10` | Win+number | Open the app or switch to it. |
| `taskbar-new-1` through `taskbar-new-10` | Win+Shift+number | Request a new instance. |
| `taskbar-last-1` through `taskbar-last-10` | Win+Ctrl+number | Return to the app's last active window. |
| `taskbar-admin-1` through `taskbar-admin-10` | Win+Ctrl+Shift+number | Request a new instance as administrator. Windows handles any elevation prompt. VeyloraRx stays unelevated. |
| `sound-output` | Win+Ctrl+V | Open output selection, spatial audio and the mixer on supported Windows builds. |
| `clock-flyout` | Win+Alt+D | Toggle the Windows date and time flyout. |
| `quick-assist` | Win+Ctrl+Q | Request Quick Assist. Windows controls availability and connection consent. |

[Dispatch tests](../tests/VeyloraRx.Controls.Tests/TaskbarControlsTests.cs) verify the key sequence and reverse releases without sending input to other applications. [Private desktop tests](../tests/VeyloraRx.Tests/WindowsHandoffTests.cs) check a rejected handoff and a preview followed by simulated activation. Physical focus, taskbar ordering and feature availability still require comparison with the stock desktop.

## Accessibility and input

Search for `toggle` to compare the [accessibility shortcuts](Accessibility-actions.png) without invoking them. Search for `input` to see the [keyboard layout shortcuts](Input-layouts.png).

Use `VeyloraRxCtl access magnifier` to see the actions and the separate settings page. Windows-key shortcuts reveal Windows before dispatch. The two Left Alt combinations leave the dock in place. Release held modifiers before invoking a shortcut.

| Search by ID | Action and shortcut |
| --- | --- |
| `magnifier-zoom-in`, `magnifier-zoom-out`, `magnifier-close` | Open or zoom in with Win+Plus, zoom out with Win+Minus, or close with Win+Esc |
| `narrator-toggle`, `on-screen-keyboard` | Toggle Narrator with Win+Ctrl+Enter or the on-screen keyboard with Win+Ctrl+O |
| `live-captions`, `color-filters-toggle` | Open live captions with Win+Ctrl+L or toggle colour filters with Win+Ctrl+C |
| `high-contrast-toggle`, `mouse-keys-toggle` | Press Left Alt+Left Shift with Print Screen for high contrast or Num Lock for Mouse Keys |
| `voice-typing-focus` | Focus an open voice typing window with Win+Alt+H |
| `input-language-next`, `input-language-previous` | Next layout with Win+Space or previous layout with Win+Shift+Space |
| `input-option-previous` | Return to the previously selected input option with Win+Ctrl+Space |

Windows controls the [accessibility shortcuts](https://support.microsoft.com/en-us/accessibility/windows/windows-keyboard-shortcuts-for-accessibility) and [keyboard layout selection](https://support.microsoft.com/en-us/accessibility/windows/keyboard-shortcuts-in-windows). The colour filter shortcut must be enabled in Settings. [Live captions](https://support.microsoft.com/en-us/accessibility/windows/use-live-captions-to-better-understand-audio) can require first-use setup. Keyboard changes depend on the installed layouts. The automated tests check the requested key sequence and cleanup. Confirm the observed effect on each supported Windows build.

## Administration and diagnostics

Run `VeyloraRxCtl tool event-viewer` to open Event Viewer directly, or `VeyloraRxCtl tool resource-monitor --json` for a structured response. The shell accepts one exact lower-case ID from the table below. It rejects executable names, console paths, extra switches and IDs from other categories. A `handed_off` result confirms the launch request. Windows decides whether the console can finish opening.

Run `VeyloraRxCtl access native:` to browse all eleven tools without launching one. Use the list arrows to page from [management consoles](Administration.png) to [diagnostic utilities](Diagnostics.png). Select a result and choose **Open**. Windows owns any consent prompt and the tool itself.

| Look for | Catalogue IDs |
| --- | --- |
| Devices, services and scheduled tasks | `device-manager`, `services`, `task-scheduler` |
| Computer and disk management | `computer-management`, `disk-management` |
| Event logs and certificate stores | `event-viewer`, `user-certificates`, `computer-certificates` |
| System information and diagnostics | `system-information`, `resource-monitor`, `directx-diagnostics` |

VeyloraRx resolves eight registered consoles through the system copy of `mmc.exe` and three utilities through `msinfo32.exe`, `resmon.exe` and `dxdiag.exe`. The launcher uses fixed system-directory paths. Search text never supplies executable arguments. The icon worker reads installed Windows resources and executable icons. A missing icon falls back to a Fluent symbol. The `folder` command accepts only Explorer destinations.

## Explorer destinations

Open the [VeyloraRx browser](Files.md) with `VeyloraRxCtl files`. Choose **Recycle Bin** or **Network** in the sidebar or compact **Actions** menu. Windows handles any subsequent actions, including restore. Use **Actions → Open in Windows File Explorer** for the current folder, shell extensions, security properties, bulk transfers and cross-volume moves. **Windows File Explorer** remains a separate launcher command. The file browser keeps its copy or move selection within the session and leaves the Windows clipboard alone.

Use `VeyloraRxCtl access shell:` to filter the panel. Select a row to open it. For a direct handoff use `VeyloraRxCtl folder downloads --json`. The client accepts a single lower-case ID and VeyloraRx checks it against this fixed list. Arbitrary paths, URI input and unrelated controls are rejected.

In a standalone file window, press **Ctrl+L** and enter a name from the last column. Matching ignores case and requires the entire address. Windows opens the destination separately.

| Folder ID | Windows destination | Address |
| --- | --- | --- |
| `this-pc` | This PC | `shell:MyComputerFolder` |
| `downloads` | Downloads | `shell:Downloads` |
| `documents` | Documents | `shell:Personal` |
| `pictures` | Pictures | `shell:My Pictures` |
| `videos` | Videos | `shell:My Video` |
| `music` | Music | `shell:My Music` |
| `desktop` | Desktop | `shell:Desktop` |
| `recycle-bin` | Recycle Bin | `shell:RecycleBinFolder` |
| `network-folder` | Network | `shell:NetworkPlacesFolder` |
| `control-panel` | Control Panel | `shell:ControlPanelFolder` |
| `apps-folder` | All applications | `shell:AppsFolder` |
| `windows-tools` | Windows Tools | `shell:Common Administrative Tools` |
| `network-connections` | Network connections | `shell:ConnectionsFolder` |
| `printers-folder` | Printers | `shell:PrintersFolder` |
| `fonts-folder` | Fonts | `shell:Fonts` |
| `libraries` | Libraries | `shell:Libraries` |
| `profile` | User profile | `shell:Profile` |
| `recent-items` | Recent items | `shell:Recent` |
| `send-to` | Send to destinations | `shell:SendTo` |
| `startup-folder` | Startup folder | `shell:Startup` |

[![Explorer destinations in the Windows access panel](Folders.png)](Folders.png)

Windows resolves the [known folders](https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid). VeyloraRx requests shell icons on the existing background worker and falls back to a Windows symbol. A `handed_off` reply records acceptance by the shell. Policy and folder availability can still affect the result.

The [read-only probe](../tools/ProbeFolders.cs) resolved all 20 names through `SHParseDisplayName` on Windows build 26300 x64. It does not open an Explorer window or enumerate contents. In a separate interactive safe-mode check, `VeyloraRxCtl folder control-panel --json` returned `handed_off` and Explorer opened **All Control Panel Items**. Run it on each target configuration and record actual opening separately.

```text
dotnet publish tools/ProbeFolders.cs -c Release -r win-x64 -o artifacts/folders-probe
artifacts\folders-probe\ProbeFolders.exe
```

## The interaction contract

VeyloraRx requests **Takeover** by default with Explorer running; `--safe` leaves Windows controls visible. The dock, bar, search and supported replacements must appear before ownership is acquired. Feature ownership is conditional on readiness. **Show Windows controls** must be a labelled action on the bar, in the Start context menu, in Settings, in command search and in the quick-link menu. The guard owns the dedicated `Ctrl+Shift+F11` recovery shortcut; schema version 1 fixes this chord and does not permit rebinding. Check registration before takeover and yield ownership on conflict. Configurable recovery chords are future work and must preserve reachability before a new binding can be accepted.

Reveal is a **latched mode**. Release every captured Windows key and gesture, relinquish occupied edges, withdraw VeyloraRx overlays and expose Explorer taskbars, native tray, Start, Snap, Task View, OSD and banners. Restore the user’s original auto-hide preference. When it is on, expose the edge and explain where to point or use `Win+T`. Do not steal focus, wait for a timeout or retake control after a menu closes. Offer a small, movable, non-topmost **Resume VeyloraRx** window in the normal task list with keyboard and screen reader support. The recovery chord, a new launch and `VeyloraRxCtl resume` can also resume. Recheck prerequisites every time. Quit leaves Windows in its original state.

A search result tagged **Windows** opens an approved native destination or invokes Reveal with the native action and its real shortcut displayed. For a UI without a reliable activation contract, reveal the desktop and put focus on an accessible instruction such as “Press Win+N to open Windows notifications”. Do not synthesize security sequences. When a deep link fails or opens an unexpected page, offer the Settings home, the appropriate control panel and Reveal. Distinguish “opened Windows” from “setting changed”.

## Access matrix

**F** means VeyloraRx performs the task. **W** opens a Windows application, verb or page. **R** reveals the original surface. **P** passes the original shortcut or interaction through unchanged. **G** means optional integration, gated on runtime support and a successful compatibility test. The last column defines an observable release check. The [Microsoft shortcut list](https://support.microsoft.com/en-us/windows/keyboard-shortcuts-in-windows-dcc61a57-8ff0-cffe-9796-cb9706c75eec) is the starting point for each build’s keyboard checks.

| Windows capability | VeyloraRx entry and route | Required check |
|---|---|---|
| Start, All Apps, recommendations, account menu, Search, Run | **F** launcher and app catalogue. **R** Windows Start, native Search and Run entries. Keep `Ctrl+Esc` for Start and `Win+R` for native Run by default. | A native-only Start item, a Store app and a Run command work. Restore Windows Search even when the VeyloraRx index fails. |
| Taskbar, pinned programs, jump lists, progress, thumbnail toolbars, taskbar settings | **F** dock, active windows and pins. **R** Windows taskbar. **W** `ms-settings:taskbar`. | Use a native recent item and a taskbar-only app action. Pin order, alignment and auto-hide match the original on return. |
| Tray, overflow, flyouts, app context menus and background utilities | **R** Windows tray button in the status cluster. **G** optional mirror. Windows remains authoritative. | Access a previously running VPN client, a newly started utility and an overflow icon. Their real menus and double-click actions work. |
| Desktop, wallpaper, icons, context menus, Recycle Bin, file operations, network shares and cloud placeholders | **P** Explorer desktop. **W** File Explorer, This PC, known folders, properties and system verbs. **F** shelf and show desktop. | Right-click the desktop, open a UNC location, use a shell extension and restore a recycled file without losing Explorer ownership. |
| App switching, Alt+Tab, Alt+Esc, desktop peek and minimize | **F/G** switcher, overview and show desktop. **P** unowned chords. **R** native switching, including tab groups where enabled. | Reverse, cancel and commit with only keys. Cross-integrity or inaccessible windows still appear through Windows. |
| Virtual desktops, names, reordering, moving apps, all-desktop pins | **F** current-desktop window list, New virtual desktop, Previous desktop, Next desktop and Task View. **P** native desktop chords. **R** Task View, `Win+Tab`. | Create, rename, switch and close a second desktop, including moving an app. No reliance on a private desktop list. |
| Snap layouts, groups, assist, maximize hover, display transfer | **F** select a window and press `Ctrl+S` or choose **Snap** for ten zones. Use **Layout → Undo last arrangement** to restore it. **P** pass through unsupported drag/arrow cases and `Win+Shift+Arrow`. **R** native Snap. | Restore native suggestions and groups, test portrait, negative coordinates, maximized windows and display change while dragging. |
| Quick Settings, radios, VPN, cast, projection, nearby sharing, tethering | **F/G** Control Centre. **W** network, Bluetooth and display pages. **R** native `Win+A`. **P** `Win+K` and `Win+P`. | See OS-managed VPN and genuine airplane mode. Policy denial and absent hardware have the same effect as stock Windows. |
| Audio, application mixer, spatial sound, communication devices, microphone, media and volume OSD | **F** levels and sessions. **G** transport and custom OSD. **W** Sound and volume mixer. **R** native output selector. | Switch the default endpoint through Windows, disconnect it and verify the VeyloraRx view follows. One OSD per action. |
| Notifications, inline actions, focus, DND, calendar | **F** local centre and calendar. **G** Windows mirror with consent. **R** original `Win+N`. **W** notification settings. | Reply to a real actionable notification through Windows. Permission revocation leaves the native history and banners accessible. |
| Clock, language, IME, emoji, dictation, touch keyboard, handwriting | **F** calendar and layout display. **W** Date & time, Language & region. **P** `Win+Space`, `Win+.` and `Win+H`. **R** native indicators. | Compose with an IME, change layouts, select an emoji and verify local time, calendar and date formats. |
| Clipboard, sync, snipping, recording, OCR, printing | **F/G** optional local history, annotation, text recognition and picker. **P** Snipping Tool, Print Screen and app printing. **R** Windows clipboard. **W** Printers & scanners. | With VeyloraRx history disabled, Windows history and sync settings remain reachable. Native capture and printing work independently of VeyloraRx. |
| Widgets, gaming, virtual assistants, Store, installed vendor tools | **P** `Win+W`, `Win+G` and unassigned system or vendor shortcuts. **W** installed app activation. **R** OEM and edition-specific shell controls. | Exercise installed features on a stock comparison account. Missing components are labelled accurately. |
| Accessibility, Narrator, Magnifier, contrast, colour filters, captions, Sticky Keys and on-screen keyboard | **W** Accessibility in Control Centre. **P** `Win+U`, `Win+Ctrl+Enter`, `Win+Plus`, `Win+Ctrl+L` and assistive key sequences. **R** native desktop. | A screen reader and keyboard alone can reach Reveal, navigate Start and return. No capture of assistive input during rebinding. |
| Accounts, lock, switch user, sign-out, sleep, hibernate, power and security | **F/W** account and power section with confirmation. **P** `Win+L`, `Ctrl+Alt+Del`, secure desktop, UAC and emergency paths. | Cancel a UAC prompt, lock and unlock, switch sessions and resume. No VeyloraRx overlay on a secure desktop. |
| Administration, Terminal, Task Manager, management consoles and system tools | **F/W** quick links include standard and elevated Terminal, Event Viewer, Device Manager, disk and computer management, Mobility Center, network connections, Power Options and Task Manager. **P** `Ctrl+Shift+Esc`. **R** Windows Win+X. | Task Manager works if the VeyloraRx UI hangs. Administrative tools preserve system policy and UAC. |
| Settings, Control Panel, update, recovery, apps, privacy, security, storage, devices and optional features | **W** searchable links, Settings home, Control Panel and Windows Security. **P** `Win+I`. **R** native search for future or unlisted features. | Every configured destination opens the intended page or reports a native route. Test one restricted page and one unknown URI per release. |
| Removable media, battery, power plans, brightness, HDR, docking and external displays | **F/G** safe eject, battery and supported sliders. **W/R** display, energy, HDR and Windows removal UI. | Busy media is never declared removable. A nonresponsive monitor cannot block navigation or Reveal. |
| Touch, pen, precision touchpad, multiple monitors, fullscreen, Remote Desktop | **F** pointer navigation and per-display surfaces. **G** gestures. **P/R** Windows gesture configuration, remote session keys and fullscreen controls. | No duplicate swipe, trapped pointer or inaccessible monitor edge. Verify detach, reconnect, different DPIs and a remote session. |

## Boundaries for Windows integration

- **Appbars and taskbar visibility.** [Appbar registration](https://learn.microsoft.com/en-us/windows/win32/shell/application-desktop-toolbars) negotiates space with Explorer. It does not guarantee control of Explorer’s own windows. Keep taskbar discovery and visibility in a separate adapter. Confirm window class, process identity, logon session, monitor and expected bounds before a reversible operation. Do not repeatedly hide unknown windows. A failed ownership check returns the surface to Windows.
- **Tray.** [Shell_NotifyIcon](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area) describes an application managing its own icons. The proposed baseline uses Explorer for other apps’ icons. Private tray traffic and registry discovery are not a supported enumeration interface. No proxy window or intercepted application messages are required for the baseline. An optional mirror must pass the entire tray row and retain Reveal even if it appears complete.
- **Desktops and previews.** [IVirtualDesktopManager](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ivirtualdesktopmanager) supports desktop membership and specific window operations. Do not infer a supported create, enumerate, rename or switch API. Use [DWM thumbnails](https://learn.microsoft.com/en-us/windows/win32/dwm/thumbnail-ovw) while visible and fall back to icons when unavailable. Respect [foreground activation restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow).
- **Keys.** [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) reserves Windows-logo combinations for the OS. Use it for available non-reserved shortcuts. A guarded [low-level keyboard callback](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc) is a compatibility option for explicit takeover chords on the interactive desktop only. No injection into applications, event recording or logging of typed text. If disabled, late or unable to enqueue, yield the chord. Start, search and every panel have clickable controls regardless of shortcut availability.
- **Identity and consent.** Microsoft documents a [listener capability and consent](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/notification-listener) and [package identity for Windows OCR](https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr?view=winrt-26100). The portable profile must work without either. Offer a signed identity-bearing distribution of the same AOT binaries only after activation, permissions and startup are qualified. Qualify packaged and portable capabilities independently. Keep native notifications active when coverage is incomplete.
- **System destinations.** Check [Settings URI availability](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app) by build, edition and hardware. Review the destinations in `src/VeyloraRx.Controls/SystemControls.cs` individually. Use [ShellExecuteExW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shellexecuteexw) with validated targets and verbs. Separate user-selected files and approved system links from untrusted text.

## Ownership, failure and recovery protocol

Session-local windows and registrations belong to one interactive session. Some preferences can affect more than one session for the same user. Hold a separate per-user lease before changing a shared preference. If another session owns that lease, leave the preference unchanged and yield the affected feature. Never replay a stale journal over a live owner. Recovery may unregister only VeyloraRx-owned appbars and must rediscover Explorer after a restart.

1. **Start safely.** Acquire one owner per interactive user/session. Recover any stale transaction for this session before accepting a new one. Verify Explorer is present and responsive. Start the guard from the same signed executable in guard mode. It owns the recovery chord and holds the actual process handle. Wait for its ready acknowledgement, an accessible first VeyloraRx frame and a successful command round trip.
2. **Prepare.** Write a versioned per-session journal in the user’s local application data. Record owner identity and creation time, transition generation, exact original values including absence, expected VeyloraRx values, intended operation, completion flag and observed outcome. Use an allowlist of reversible operations. Flush intent before mutation and verify after. Never execute a command or arbitrary registry path from this file.
3. **Take over.** Negotiate appbars, expose replacements, then switch ownership one surface at a time. Register the recovery action independently of the UI queue. Only consume an input after its handler is ready. On failure undo affected operations in reverse order. A missing guard, inaccessible Reveal, broken focus path or uncertain taskbar state aborts takeover entirely.
4. **Give back.** Stop consuming input first. Cancel panel focus and pointer capture, withdraw previews and overlays, unregister the appbars, restore visibility and only those persistent values still matching VeyloraRx’s changes. Verify the native desktop, report discrepancies and retain unresolved journal entries. Never overwrite a newer user preference. Repeat calls must be harmless.
5. **Handle a hang.** A guard request to reveal first asks the UI to yield. If the UI misses a bounded acknowledgement, the guard revokes the current generation and restores native surfaces independently. If VeyloraRx windows or hooks still block access, it may end only its verified, unresponsive VeyloraRx instance and replay recovery. Preserve the journal until postconditions pass. A stale UI may never reacquire ownership without a new handshake.
6. **Handle failure or replacement.** On guard loss the UI releases takeover. On UI exit the guard restores any outstanding transaction even after an apparent clean exit. On Explorer restart, invalidate handles and registrations and return to native access until rediscovery. If both processes die, recovery runs at the next launch or via `VeyloraRx.exe --restore` from Task Manager’s **Run new task**. Store a recovery shortcut outside the VeyloraRx UI. Never depend on an always-running service, elevated privileges or changing Winlogon.

## Release evidence

Compare a normal Windows session with Takeover, Reveal, Resume, per-feature failure and final exit on the same build and account. Save build, edition, architecture, monitor topology, device capabilities, route used and observed result per row. Record an unavailable baseline separately from a failed VeyloraRx route. Verify keyboard, pointer and assistive access. Test Explorer restart, guard loss, process termination, failed settings write, competing appbar, disconnected monitor, remote session, logoff and a cold start with an interrupted journal.

A missing route for any working Windows feature blocks takeover qualification on that configuration. Retain a usable Windows desktop there and report the exact degraded capability. A green matrix documents the tested scope only. New Windows builds require a repeated comparison.
