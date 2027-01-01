# Desktop themes on Windows

Open **Settings → Appearance and themes** or type `#` in the launcher. Each family offers automatic, light and dark choices. [Preset names and commands](Appearance.md) also cover Midnight and High contrast. The selection changes VeyloraRx surfaces. Explorer, application frames and Windows dialogs keep their own appearance.

## What the four choices change

| Family | Applications | Running feedback | Launcher entrance |
| --- | --- | --- | --- |
| VeyloraRx | Full-width labelled strip, separate header groups on wide screens | Native app images with task labels | 8 units right and 10 down to rest, 180 ms |
| Windows 11 | Flush panel, 44-unit tiles, 24-unit icons, centred or left | Lower line widens on the active task | Rises 14 units in 160 ms |
| macOS 27 | Content-sized floating dock, 58-unit tiles, 48-unit icons | Dot below the icon, highlighted active tile | Rises 24 units in 220 ms |
| Fedora 45 KDE Plasma | Floating panel with left-hand 46-unit tiles and 32-unit icons | Top edge marker and tinted selection | Slides 12 units from the left in 120 ms |

Measurements are VeyloraRx design choices in logical pixels at 96 DPI. The desktop converts them at each monitor's scale. The timings are tuned for short Windows interactions. They are not measurements of the other systems.

## Windows 11

A read-only inspection of available Explorer personalisation controls informed the taskbar height, icon scale, search capsule and status grouping. The Windows theme files on the reference machine include light and dark app modes. Installed themes vary by device. The inventory included alignment, grouping on primary and secondary monitors, animation, widgets, show desktop and tablet auto-hide. Some settings vary by build and policy. A registry value alone does not establish that a feature is enabled or supported.

[Microsoft's taskbar guide](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows) distinguishes alignment, search display, pinning, tray visibility, badges and multi-display options. [Windows geometry guidance](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry) distinguishes square screen edges from rounded flyouts and smaller controls.

VeyloraRx uses a 48-unit minimum panel, 8-unit popup corners and 4-unit control corners. The leading window command precedes the optional search button. Applications centre within the available space, shifting away from the clock when necessary. **Windows taskbar alignment** in VeyloraRx Settings stores an independent left-alignment flag, off by default. No personal taskbar layout, pin list or accent is imported. Automatic colour follows the Windows app colour preference. Use **Show Windows controls** for Windows-specific widgets, notification area extensions and native taskbar settings.

**Windows taskbar search** cycles through **Search box**, **Icon and label**, **Icon only** and **Hidden**. The corresponding `windowsSearch` values are `Box`, `Label`, `Icon` and `Hidden`. Existing profiles default to `Box`. The four choices reserve 220, 112, 48 and 0 logical pixels respectively. The dock uses the same width calculation for task capacity and placement. Below 720 logical pixels the dock omits the search, controls and clock group to preserve space for applications. This does not change the saved preference.

### Windows options and their equivalents

Use **Settings → Personalisation → Taskbar** in Windows to explore the choices available on a particular device. The following examples from [Microsoft's taskbar settings](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows) describe capabilities. Selecting the VeyloraRx theme leaves the Windows settings alone.

| Windows capability | Where to use it |
| --- | --- |
| Centre or left alignment | Choose independently in VeyloraRx. A change in Explorer does not move the VeyloraRx dock. |
| Search box, icon with label, icon alone or hidden | Cycle **Windows taskbar search** in VeyloraRx Settings. Visible search buttons open the launcher. Use **Win+S** for Windows Search. |
| Taskbar across displays and automatic hiding | Configure Windows taskbar behaviour in Windows. VeyloraRx has separate display and dock auto-hide controls. |
| App badges, tray overflow, privacy indicators and touch keyboard | Reveal Windows controls to use the live system tray and taskbar. A running indicator in the theme reports window activity only. |

## Fedora 45 KDE Plasma

[Fedora's release overview](https://fedoramagazine.org/whats-new-in-fedora-kde-plasma-desktop-45/) identifies Plasma 6.8 and describes Breeze's rounded item highlights and menu click feedback. [KDE's panel documentation](https://docs.kde.org/stable_kf6/en/plasma-desktop/plasma-desktop/panel.html) separates the launcher, task manager and system tray. [Plasma 6](https://kde.org/announcements/megarelease/6/) introduced a floating panel by default.

The panel floats 8 units from the edge and uses a 10-unit radius. Commands and tasks start on the left. A small search glyph leaves room for applications. System actions and the clock occupy the opposite end. The launcher places the preview on the left and uses a rounded, outlined selection with press feedback. [Breeze colours](https://github.com/KDE/qqc2-breeze-style/blob/master/style/BreezeLight.colors) inform the pale grey and charcoal pair. The accent is darker on pale controls to keep small icons legible. The panel exposes Windows tasks and desktops. It does not load Plasma widgets or run KWin effects.

## macOS 27 Golden Gate

[Apple's macOS 27 overview](https://www.apple.com/os/macos/) emphasises readability and consistency in Liquid Glass. [Apple's Dock settings](https://support.apple.com/guide/mac-help/change-desktop-dock-settings-mchlp1119/mac) distinguish application size, magnification, placement, automatic hiding and running indicators. [Apple's accessibility guidance](https://developer.apple.com/design/human-interface-guidelines/accessibility) informs the emphasis on stable focus, contrast and alternatives to motion.

VeyloraRx keeps a continuous command bar opposite a compact dock. Large icons, a separate dot gutter, 22-unit dock corners and a capsule search field distinguish this layout. The search field and selected dock tiles have a tinted surface, a bright inner lip and a darker rim. Opaque GDI drawing avoids sampling desktop content or allocating a blur surface. Optical refraction, pointer magnification, the Genie effect and per-application Mac menus remain outside this implementation.

## VeyloraRx

The original style retains the labelled task strip, navy and teal dark palette, pale blue light palette, Midnight and High contrast. At 1,240 logical pixels the header separates into three groups. Below this threshold the groups join to keep the controls usable. The picker and the running shell share the same base, foreground and accent values.

## Performance, recovery and accessibility

- The application still uses Windows for application activation, icons, search actions, virtual desktops, work areas, permissions and recovery. The header remains available in all families. **Ctrl+Shift+F11** reveals Windows during guarded takeover.
- The usable appbar grant determines capacity. At 720 logical pixels or more, Windows and Plasma reserve space for search, quick settings and calendar. Narrower grants return that space to tasks. Hidden clock text falls back to a Calendar command. The clock string is shared between monitors and formatted when the displayed minute changes.
- A newly opened panel uses one temporary window timer with a nominal 16 ms interval. Position comes from monotonic elapsed time and cubic easing. Late frames skip ahead. A frame moves the existing HWND without resizing, changing z-order or stealing focus. No idle animation loop runs. Closing, repositioning or disposing retires the timer. A registration failure restores the target immediately. The recovery heartbeat has its own timer ID.
- Windows client-area animation settings and high contrast gate the entrance. The explicit High contrast preset suppresses it too. See [SystemParametersInfoW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow). No changes to system animation or contrast settings are required.
- TUnit measures allocations on the executing thread for 1,024 eased offsets per family after warm-up. That measurement covers the interpolation math only. Separate isolated desktop tests exercise physical control bounds, monitor grants, alignment persistence, timer failure and delayed delivery. They do not measure compositor latency or GPU memory.
