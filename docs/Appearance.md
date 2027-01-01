# VeyloraRx appearance

Press **Ctrl+Alt+Space** and type `#`, or choose **Appearance and themes** in Settings. Click a tile to apply it immediately. The outline follows the arrow keys and the checkmark shows the applied preset. Press **Enter** to apply the highlighted tile. **Esc** clears the filter.

<p>
  <img src="ThemeGalleryLight.png" width="49%" alt="Light appearance gallery">
  <img src="ThemeGalleryDark.png" width="49%" alt="Dark appearance gallery">
</p>

These compact previews use the shell's drawing code offscreen. Native input and window controls appear in the live gallery.

Type a name after `#` to search. For example, `# Fedora` finds the three Plasma choices. When the launcher has less space, it automatically uses the list with the same options.

**Automatic** follows the Windows app colour preference. **Light** and **Dark** keep their colours independently. Choose any of the five original styles along the bottom to return to the full-width dock. Changing a style keeps the configured dock edge, auto-hide, pin order, layout density and display policy. One preference applies to all VeyloraRx displays.

## Compare the styles

The screenshots below show the earlier launcher layout. See [desktop research, current dimensions and motion](Desktop-themes.md) for the latest styling. The live gallery renders each miniature from the current palette.

These are VeyloraRx interpretations of familiar desktop controls. Each pair shows the same Windows access query in an isolated preview profile. Windows continues to supply the installed application icons, shortcuts, security controls and native dialogs. The presets leave your wallpaper, Windows theme, app windows and keyboard shortcuts unchanged.

### Windows 11

The edge-to-edge taskbar centres the application group by default. Choose **Windows taskbar alignment** in VeyloraRx Settings to switch between **Left** and **Centred**. Choose **Windows taskbar search** to cycle between **Search box**, **Icon and label**, **Icon only** and **Hidden**. These choices affect only the Windows theme in VeyloraRx. Windows keeps its own settings. The launcher has an underlined search field and a blue selection marker. A wider underline distinguishes the active application.

<p>
  <img src="Windows11Light.png" width="49%" alt="Windows 11 light with a blue selection marker">
  <img src="Windows11Dark.png" width="49%" alt="Windows 11 dark with the preview on the right">
</p>

### macOS 27

The continuous menu strip accompanies a floating dock with larger app icons and running dots. Blue selection accents, a pill-shaped search field and bright inner edges use opaque Windows drawing primitives.

<p>
  <img src="macOS27Light.png" width="49%" alt="macOS 27 light with a pill-shaped search field">
  <img src="macOS27Dark.png" width="49%" alt="macOS 27 dark with a violet selection and rounded preview">
</p>

### Fedora 45 KDE Plasma

A floating panel groups applications on the left and system controls on the right. Breeze colours distinguish the selected row with a rounded outline. The preview sits to the left of the results. Running apps have an indicator above the icon.

<p>
  <img src="Plasma45Light.png" width="49%" alt="KDE Plasma light with the preview on the left">
  <img src="Plasma45Dark.png" width="49%" alt="KDE Plasma dark with a cyan selection outline">
</p>

### VeyloraRx

The original family keeps its full-width labelled dock. At 1,240 logical pixels or more, three separate groups organise the top controls. Narrower displays use one continuous bar.

Windows and Plasma show additional search, quick settings and calendar buttons when their panel has at least 720 logical pixels of usable width. If the panel is narrower, use the top bar or launcher. Turning off the clock leaves Calendar available.

## Command line

Use `VeyloraRxCtl theme` to read the active preset. Run `VeyloraRxCtl theme macOS27Dark` to apply a preset. The stored names are case-sensitive.

| Style | Automatic | Light | Dark |
| --- | --- | --- | --- |
| Windows 11 | `Windows11` | `Windows11Light` | `Windows11Dark` |
| macOS 27 | `macOS27` | `macOS27Light` | `macOS27Dark` |
| Fedora 45 KDE Plasma | `Plasma45` | `Plasma45Light` | `Plasma45Dark` |
| VeyloraRx classic | `System` | `Light` | `Dark` |

The two additional classic names are `Midnight` and `HighContrast`. The existing version 1 settings file stores the selected name. To use the original Windows controls with any style, select **Show Windows controls**. During guarded takeover, **Ctrl+Shift+F11** also reveals Windows.
