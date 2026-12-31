# VeyloraRx appearance

Press **Ctrl+Alt+Space** and type `#`, or choose **Appearance and themes** in Settings. Click a tile to apply it immediately. The outline follows the arrow keys and the checkmark shows the applied preset. Press **Enter** to apply the highlighted tile. **Esc** clears the filter.

![The VeyloraRx gallery with macOS 27 Dark selected](AppearanceDark.png)

Type a name after `#` to search. For example, `# Fedora` finds the three Plasma choices. When the launcher has less space, it automatically uses the list with the same options.

**Automatic** follows the Windows app colour preference. **Light** and **Dark** keep their colours independently. Choose any of the five original styles along the bottom to return to the full-width dock. Changing a style keeps the configured dock edge, auto-hide, pin order, layout density and display policy. One preference applies to all VeyloraRx displays.

## Compare the styles

These are VeyloraRx interpretations of familiar desktop controls. Each pair shows the same Windows access query in an isolated preview profile. Windows continues to supply the installed application icons, shortcuts, security controls and native dialogs. The presets leave your wallpaper, Windows theme, app windows and keyboard shortcuts unchanged.

### Windows 11

Blue focus indicators, an underlined search field and a centred compact dock. Running apps have a line beneath them. The active line is wider.

<p>
  <img src="Windows11Light.png" width="49%" alt="Windows 11 light with a blue selection marker">
  <img src="Windows11Dark.png" width="49%" alt="Windows 11 dark with the preview on the right">
</p>

### macOS 27

Rounded controls, violet highlights and a floating dock with larger app icons and running dots. At a bar width of 1,240 logical pixels or more, the top controls form three separate groups. At smaller widths they use a continuous bar. The surfaces use solid native fills.

<p>
  <img src="macOS27Light.png" width="49%" alt="macOS 27 light with a pill-shaped search field">
  <img src="macOS27Dark.png" width="49%" alt="macOS 27 dark with a violet selection and rounded preview">
</p>

### Fedora 45 KDE Plasma

A left-aligned dock, small corner radii and a cyan selection outline. The preview sits to the left of the results. Running apps have an indicator above the icon.

<p>
  <img src="Plasma45Light.png" width="49%" alt="KDE Plasma light with the preview on the left">
  <img src="Plasma45Dark.png" width="49%" alt="KDE Plasma dark with a cyan selection outline">
</p>

## Command line

Use `VeyloraRxCtl theme` to read the active preset. Run `VeyloraRxCtl theme macOS27Dark` to apply a preset. The stored names are case-sensitive.

| Style | Automatic | Light | Dark |
| --- | --- | --- | --- |
| Windows 11 | `Windows11` | `Windows11Light` | `Windows11Dark` |
| macOS 27 | `macOS27` | `macOS27Light` | `macOS27Dark` |
| Fedora 45 KDE Plasma | `Plasma45` | `Plasma45Light` | `Plasma45Dark` |
| VeyloraRx classic | `System` | `Light` | `Dark` |

The two additional classic names are `Midnight` and `HighContrast`. The existing version 1 settings file stores the selected name. To use the original Windows controls with any style, select **Show Windows controls**. During guarded takeover, **Ctrl+Shift+F11** also reveals Windows.
