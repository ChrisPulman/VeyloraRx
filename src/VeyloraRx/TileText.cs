// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Static semantic icons and contextual instructions. All glyphs use Windows Fluent Icons.</summary>
internal static class TileText
{
    /// <summary>Defines the windows.</summary>
    internal const string Windows = "\uEE50";

    /// <summary>Defines the search.</summary>
    internal const string Search = "\uE721";

    /// <summary>Defines the layout.</summary>
    internal const string Layout = "\uECA5";

    /// <summary>Defines the desktops.</summary>
    internal const string Desktops = "\uEE50";

    /// <summary>Defines the close.</summary>
    internal const string Close = "\uE8BB";

    /// <summary>Defines the arrow.</summary>
    internal const string Arrow = "\uE76C";

    /// <summary>Resolves the glyph for a launcher item.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The resulting icon value.</returns>
    internal static string Icon(in Tile row) => row.Verb switch
    {
        "open" => PageIcon(row.Target),
        ShortcutGuide.BrowserVerb or ShellModel.MoreFiles => PageIcon("Files"),
        ShellModel.ArrangeVerb => row.Target switch
        {
            "Columns" => "\uE89A",
            "Rows" => "\uE8E3",
            "Undo" => "\uE7A7",
            _ => Layout,
        },
        "reveal" => "\uE8A9",
        ShellModel.NativeVerb => WindowsShortcuts.Icon(row.Target),
        ShellModel.ConflictVerb => "\uE7BA",
        OutputReading.Verb or "control" or "screens" => row.Chart.IsEmpty ? WindowsShortcuts.ControlIcon(row.Target) ?? "\uE7F4" : "\uE9D9",
        "launch" => "\uE8A5",
        "workspace" or "desktop" => Desktops,
        "window" => Windows,
        ShellModel.SnapVerb => Layout,
        "task" or "plan" => "\uE823",
        "copy" => "\uE8C8",
        _ => ToolIcon(row.Verb),
    };

    /// <summary>Pages Icon.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The resulting page icon value.</returns>
    internal static string PageIcon(string page) => page switch
    {
        "Access" => "\uE8A9",
        "Performance" => "\uE9D9",
        "Windows" => Windows,
        "Controls" => "\uE9E9",
        "Settings" => "\uE713",
        "Pins" => "\uE718",
        "Clipboard" => "\uE77F",
        "Files" or "Shelf" => "\uE8B7",
        "Plans" => "\uE9D5",
        "Calendar" => "\uE787",
        _ => ToolIcon(page),
    };

    /// <summary>Names the default action for a result.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The resulting action value.</returns>
    internal static string Action(in Tile row) => row.ConfirmRemoval ? ConfirmationAction(row.Verb) : row.Verb switch
    {
        ShellModel.RebuildVerb => "Rebuild",
        ShellModel.MoreFiles => "Show more",
        ShellModel.CacheVerb => "Toggle",
        "copy" => "Copy",
        "task" => "Update",
        "window" => "Switch",
        ShellModel.SnapVerb => "Snap",
        "quit" => "Quit VeyloraRx",
        "reveal" => "Show controls",
        "dismiss" => "Dismiss",
        OutputReading.Verb or "theme" or "layout" or "screens" or ShellModel.ArrangeVerb => "Apply",
        null or "none" => "Waiting",
        _ => "Open",
    };

    /// <summary>Describes what selecting a row will do.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The resulting hint value.</returns>
    internal static string Hint(in Tile row)
    {
        if (row.ConfirmRemoval)
        {
            return "Press Enter to confirm or Esc to cancel. This request expires in 15 seconds.";
        }

        return row.Chart.IsEmpty ? StandardHint(row) : "Recent samples from left to right, on a 0–100% scale. Open Task Manager for details.";
    }

    /// <summary>Names the pending action explicitly.</summary>
    /// <param name="verb">The subject kind.</param>
    /// <returns>The confirmation button label.</returns>
    private static string ConfirmationAction(string verb) => verb == "window" ? "Close window" : "Delete plan";

    /// <summary>Describes a command without a plot.</summary>
    /// <param name="row">The selected action.</param>
    /// <returns>The contextual instructions.</returns>
    private static string StandardHint(in Tile row) => row.Verb switch
    {
        "open" => PageHint(row.Target),
        ShortcutGuide.BrowserVerb => "Open a separate file window in VeyloraRx.    Ctrl+Alt+E",
        ShellModel.MoreFiles => "Load the next group of matching files from the drive index.",
        OutputReading.Verb => row.Metadata ?? "Adjust the default sound output. Open Sound in Windows for device settings.",
        "reveal" => "Restore the Windows taskbar, Start menu and system tray. Resume VeyloraRx when ready.",
        "launch" => "Press Ctrl + P to pin or unpin. In Pinned apps, Ctrl + Up or Down changes the order.",
        "window" => "Switch to this window. Ctrl + S picks a snap zone. Ctrl + G groups this app.",
        "browse" or "file" or ShellModel.SnapVerb => row.Target,
        "layout" => "Adjust spacing, row height and control sizes across your displays.",
        "screens" => "Choose all screens, the primary screen, or follow the active window.",
        "task" => "Update this task or timer. Press Delete in the list to remove it.",
        "workspace" => "Manage your virtual desktops with Windows Task View.",
        ShellModel.NativeVerb => row.Target switch
        {
            "color-filters-toggle" => "Enable the shortcut in Colour filters settings first. This action shows the Windows taskbar.",
            "live-captions" => "Show the Windows taskbar and open live captions. Windows may ask you to set up a language.",
            "magnifier-zoom-in" => "Show the Windows taskbar and open Magnifier, or zoom in if it is already running.",
            _ => "Show the Windows taskbar and send this shortcut. Resume VeyloraRx when ready.",
        },
        ShellModel.ArrangeVerb => row.Target == "Undo"
            ? "Restore window positions from your last arrangement in this session."
            : "Arrange visible windows on this display. Undo restores the previous positions.",
        _ => ToolHint(row.Verb),
    };

    /// <summary>Tools Icon.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The resulting tool icon value.</returns>
    private static string ToolIcon(string? action) => action switch
    {
        "quit" or "Power" => "\uE7E8",
        "Notifications" or "dismiss" => "\uE91C",
        "theme" => "\uE790",
        "layout" or "edge" or "Layouts" => Layout,
        "Help" or "prefix" => "\uE897",
        ShellModel.RebuildVerb => "\uE72C",
        ShellModel.CacheVerb => "\uEDA2",
        ShellModel.EditPlanVerb => "\uE787",
        ShellModel.ZoneVerb or "clock" => "\uE917",
        "explorer" or "shelf" or "browse" => "\uE8B7",
        _ => "\uE8F1",
    };

    /// <summary>Pages Hint.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The resulting page hint value.</returns>
    private static string PageHint(string name) => name switch
    {
        "Files" => "Browse connected drives. Choose a folder or type a path, then use View and Actions.",
        "Access" => "Open Start, Quick Settings, the system tray or another Windows feature.",
        "Performance" => "See recent CPU, memory and battery readings on this device.",
        "Layouts" => "Tile your windows, choose displays or adjust the spacing of VeyloraRx.",
        "Windows" => "Find a window on this desktop. Use Ctrl and an arrow key to snap it.",
        "Settings" => "Change themes, display layouts, clock visibility and startup preferences.",
        "Controls" => "Quick access to sound, network, displays and Windows settings.",
        "Pins" => "Keep your favourite apps here. Use Ctrl + P on a search result to pin it.",
        "Plans" => "Type + and a task, or enter timer followed by minutes and a name.",
        "Clipboard" => "Manage opt-in text history for this session.",
        "Shelf" => "Drop files on the dock to save references for later.",
        _ => "Open this section and type to filter available items.",
    };

    /// <summary>Tools Hint.</summary>
    /// <param name="verb">The verb.</param>
    /// <returns>The resulting tool hint value.</returns>
    private static string ToolHint(string? verb) => verb switch
    {
        "quit" => "Restore Windows controls and close VeyloraRx.",
        ShellModel.ConflictVerb => "Confirm overwrite replaces external edits. Cancel keeps the file unchanged.",
        ShellModel.RebuildVerb => "Rescan connected drives now. Search results return as files are checked.",
        ShellModel.CacheVerb => "Off keeps new drive scans in memory. Existing cached names stay on disk.",
        "rescan" => "Recheck the search folders and restart any unavailable file watchers.",
        "control" => "Hand this action to Windows using the system control.",
        "theme" => "Apply these colours to the launcher, bar and dock.",
        ShellModel.EditPlanVerb => "Open this date or edit the appointment without saving.",
        ShellModel.ZoneVerb => "Use this time zone. Review the appointment before adding it.",
        "plan" => "Add this item to your local plans.",
        "copy" => "Copy the selected text to the Windows clipboard.",
        "shelf" => "Open the saved item. Delete removes just the reference.",
        null => "Try another term or press ? to explore available commands.",
        _ => "Press Enter to use the selected item.",
    };
}
