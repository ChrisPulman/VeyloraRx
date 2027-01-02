// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Specifies semantic icons, actions and contextual instructions for presenter rows.</summary>
public sealed class TileTextTests
{
    /// <summary>Checks that the catalogue and visual keyboard equivalents remain in sync.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ShortcutLabels()
    {
        foreach (var item in Controls.SystemControls.Items)
        {
            if (!Controls.SystemControls.RequiresNativeDesktop(item))
            {
                continue;
            }

            var row = new Tile(item.Title, ShellModel.NativeVerb, item.Id);
            await Assert.That(WindowsShortcuts.Badge(row)).StartsWith("Win");
            await Assert.That(TileText.Icon(row).Length).IsEqualTo(1);
        }

        await Assert.That(WindowsShortcuts.Badge(new(string.Empty, ShellModel.NativeVerb, "missing"))).IsEqualTo("Open");
        var reading = new Tile("CPU", "control", "task-manager") { Chart = "▂▆".AsMemory() };
        await Assert.That(TileText.Icon(reading)).IsEqualTo("\uE9D9");
        await Assert.That(TileText.Hint(reading)).Contains("samples");
    }

    /// <summary>Each supported action has its expected Fluent icon.</summary>
    /// <param name="verb">Action verb.</param>
    /// <param name="target">Action target.</param>
    /// <param name="expected">Expected glyph.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(ShellModel.RebuildVerb, "", "\uE72C")]
    [Arguments(ShellModel.CacheVerb, "", "\uEDA2")]
    [Arguments("open", "Windows", TileText.Windows)]
    [Arguments("open", "Access", "\uE8A9")]
    [Arguments("open", "Performance", "\uE9D9")]
    [Arguments("native", "", TileText.Windows)]
    [Arguments("conflict", "", "\uE7BA")]
    [Arguments("open", "Controls", "\uE9E9")]
    [Arguments("open", "Settings", "\uE713")]
    [Arguments("open", "Pins", "\uE718")]
    [Arguments("open", "Clipboard", "\uE77F")]
    [Arguments("open", "Shelf", "\uE8B7")]
    [Arguments("open", "Plans", "\uE9D5")]
    [Arguments("open", "Calendar", "\uE787")]
    [Arguments("open", "Power", "\uE7E8")]
    [Arguments("open", "Notifications", "\uE91C")]
    [Arguments("open", "Help", "\uE897")]
    [Arguments("open", "Unknown", "\uE8F1")]
    [Arguments("reveal", "", "\uE8A9")]
    [Arguments("control", "", "\uE7F4")]
    [Arguments("screens", "", "\uE7F4")]
    [Arguments("arrange", "Columns", "\uE89A")]
    [Arguments("arrange", "Rows", "\uE8E3")]
    [Arguments("arrange", "Undo", "\uE7A7")]
    [Arguments("arrange", "Grid", TileText.Layout)]
    [Arguments("open", "Layouts", TileText.Layout)]
    [Arguments("launch", "", "\uE8A5")]
    [Arguments("workspace", "", "\uEE50")]
    [Arguments("desktop", "", "\uEE50")]
    [Arguments("window", "", TileText.Windows)]
    [Arguments("task", "", "\uE823")]
    [Arguments("plan", "", "\uE823")]
    [Arguments("copy", "", "\uE8C8")]
    [Arguments("quit", "", "\uE7E8")]
    [Arguments("dismiss", "", "\uE91C")]
    [Arguments("theme", "", "\uE790")]
    [Arguments("layout", "", "\uECA5")]
    [Arguments("edge", "", "\uECA5")]
    [Arguments("prefix", "", "\uE897")]
    [Arguments(ShellModel.ZoneVerb, "", "\uE917")]
    [Arguments(ShellModel.EditPlanVerb, "", "\uE787")]
    [Arguments("clock", "", "\uE917")]
    [Arguments("explorer", "", "\uE8B7")]
    [Arguments("shelf", "", "\uE8B7")]
    [Arguments("unknown", "", "\uE8F1")]
    [Arguments(null, "", "\uE8F1")]
    public async Task Icons(string? verb, string target, string expected) =>
        await Assert.That(TileText.Icon(new(string.Empty, verb!, target))).IsEqualTo(expected);

    /// <summary>Action labels describe what Enter will do, including empty rows.</summary>
    /// <param name="verb">Action verb.</param>
    /// <param name="expected">Expected action label.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("copy", "Copy")]
    [Arguments("task", "Update")]
    [Arguments("window", "Switch")]
    [Arguments("quit", "Quit VeyloraRx")]
    [Arguments("reveal", "Show controls")]
    [Arguments("dismiss", "Dismiss")]
    [Arguments("theme", "Apply")]
    [Arguments("layout", "Apply")]
    [Arguments("screens", "Apply")]
    [Arguments("arrange", "Apply")]
    [Arguments("none", "Waiting")]
    [Arguments(ShellModel.RebuildVerb, "Rebuild")]
    [Arguments(ShellModel.CacheVerb, "Toggle")]
    [Arguments(null, "Waiting")]
    [Arguments("unknown", "Open")]
    public async Task Actions(string? verb, string expected) =>
        await Assert.That(TileText.Action(new(string.Empty, verb!, string.Empty))).IsEqualTo(expected);

    /// <summary>Each contextual hint names the selected operation and applicable gesture.</summary>
    /// <param name="verb">Action verb.</param>
    /// <param name="target">Action target.</param>
    /// <param name="expected">Distinctive expected instruction.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("open", "Windows", "Find a window on this desktop.")]
    [Arguments("open", "Settings", "Change themes, display layouts")]
    [Arguments("open", "Access", "Open Start")]
    [Arguments("open", "Performance", "See recent CPU")]
    [Arguments(ShellModel.RebuildVerb, "", "Rescan connected drives")]
    [Arguments(ShellModel.CacheVerb, "", "Existing cached names")]
    [Arguments("rescan", "", "Recheck the search folders")]
    [Arguments("native", "", "Show the Windows taskbar")]
    [Arguments("native", "color-filters-toggle", "Enable the shortcut in Colour filters settings")]
    [Arguments("native", "live-captions", "set up a language")]
    [Arguments("native", "magnifier-zoom-in", "open Magnifier")]
    [Arguments("conflict", "", "Confirm overwrite")]
    [Arguments("open", "Controls", "Quick access to sound")]
    [Arguments("open", "Pins", "Keep your favourite apps here.")]
    [Arguments("open", "Plans", "Type + and a task")]
    [Arguments("open", "Clipboard", "Manage opt-in text history")]
    [Arguments("open", "Shelf", "Drop files on the dock")]
    [Arguments("open", "Unknown", "Open this section and type to filter")]
    [Arguments("reveal", "", "Restore the Windows taskbar")]
    [Arguments("launch", "", "Press Ctrl + P")]
    [Arguments("window", "", "Switch to this window")]
    [Arguments("layout", "", "Adjust spacing, row height")]
    [Arguments("screens", "", "Choose all screens")]
    [Arguments("arrange", "", "Arrange visible windows")]
    [Arguments("arrange", "Undo", "Restore window positions")]
    [Arguments("open", "Layouts", "Tile your windows")]
    [Arguments("task", "", "Update this task or timer.")]
    [Arguments("workspace", "", "Manage your virtual desktops")]
    [Arguments("quit", "", "Restore Windows controls and close")]
    [Arguments("control", "", "Hand this action to Windows")]
    [Arguments("theme", "", "Apply these colours")]
    [Arguments(ShellModel.ZoneVerb, "", "Use this time zone")]
    [Arguments(ShellModel.EditPlanVerb, "", "Open this date")]
    [Arguments("plan", "", "Add this item to your local plans.")]
    [Arguments("copy", "", "Copy the selected text")]
    [Arguments("shelf", "", "Delete removes just the reference.")]
    [Arguments(null, "", "Try another term")]
    [Arguments("unknown", "", "Press Enter to use")]
    public async Task Hints(string? verb, string target, string expected) =>
        await Assert.That(TileText.Hint(new(string.Empty, verb!, target))).Contains(expected);

    /// <summary>Checks that near matches never acquire the meaning of a known command.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NearMatchesKeepNeutralPresentation()
    {
        string[] names =
        [
            OutputReading.Verb, ShellModel.CacheVerb, ShellModel.RebuildVerb, ShellModel.MoreFiles, "rebuild-drive-cache", "db",
            "open", "reveal", "control", "screens", "launch", "workspace", "desktop", "window", "task", "plan", "copy", "quit",
            "dismiss", "theme", "layout", "arrange", "snap", "Layouts", "none", "edge", "prefix", ShellModel.ZoneVerb, ShellModel.EditPlanVerb,
            "clock", "explorer", "shelf", "Windows", "Controls", "Settings",
            "Files", "file", "browse", "file-action", "sort",
            "Access", "Performance", "rescan", "native", "conflict", "Pins", "Clipboard", "Shelf", "Plans", "Calendar", "Notifications", "Power", "Help",
        ];
        foreach (var name in names)
        {
            for (var index = 0; index < name.Length; index++)
            {
                var unknown = string.Concat(name.AsSpan(0, index), "!", name.AsSpan(index + 1));
                var row = new Tile(name, unknown, unknown);
                await Assert.That(Desktop.IconPath(row)).IsNull();
                await Assert.That(TileText.Action(row)).IsEqualTo("Open");
                await Assert.That(TileText.Icon(row)).IsEqualTo("\uE8F1");
                await Assert.That(TileText.Hint(row)).IsEqualTo("Press Enter to use the selected item.");
                await Assert.That(Palette.CategoryTitle(row)).IsEqualTo("VEYLORARX");
                await Assert.That(TileText.PageIcon(unknown)).IsEqualTo("\uE8F1");
                await Assert.That(TileText.Hint(new(name, "open", unknown))).IsEqualTo("Open this section and type to filter available items.");
            }
        }
    }
}
