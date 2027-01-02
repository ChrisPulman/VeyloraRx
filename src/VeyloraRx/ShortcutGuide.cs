// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using VeyloraRx.Core;

namespace VeyloraRx;

/// <summary>Shares shortcut help between the launcher, Help and the running command client.</summary>
internal static class ShortcutGuide
{
    /// <summary>Control key for toggling the selected pin.</summary>
    internal const char Pin = 'P';

    /// <summary>Control key for grouping windows.</summary>
    internal const char Group = 'G';

    /// <summary>Control key for choosing a snap zone.</summary>
    internal const char Snap = 'S';

    /// <summary>Control key for another browser or, with Shift, a new folder.</summary>
    internal const char Browser = 'N';

    /// <summary>Explorer inspector key with Alt and optional Shift.</summary>
    internal const string Details = "P";

    /// <summary>Opens an independent browser without applying a command to the selection.</summary>
    internal const string BrowserVerb = "browser-guide";

    /// <summary>Searchable rows created only on first use of the guide.</summary>
    private static readonly Tile[] Items = Build();

    /// <summary>Gets the immutable list of contextual shortcuts.</summary>
    internal static ReadOnlySpan<Tile> Rows => Items;

    /// <summary>Formats only matching shortcuts. The list never executes a command.</summary>
    /// <param name="filter">Key, operation or context text.</param>
    /// <returns>One action per line.</returns>
    internal static string Describe(ReadOnlySpan<char> filter)
    {
        var result = new StringBuilder();
        foreach (ref readonly var row in Rows)
        {
            if (!row.Title.AsSpan().Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (result.Length != 0)
            {
                _ = result.AppendLine();
            }

            _ = result.Append(row.Title);
        }

        return result.ToString();
    }

    /// <summary>Builds navigation-only entries for contextual gestures from live menu definitions.</summary>
    /// <returns>Shortcut labels and their destinations.</returns>
    private static Tile[] Build()
    {
        const string Files = nameof(ShellPage.Files);
        const string Windows = nameof(ShellPage.Windows);
        const string Search = nameof(ShellPage.Search);
        const string Pins = nameof(ShellPage.Pins);
        const string Open = "open";
        List<Tile> rows =
        [
            new("Ctrl+Alt+Space    Search", Open, Search),
            new("Ctrl+Alt+E    File Explorer", BrowserVerb, string.Empty),
            new("Ctrl+Shift+F11    Show Windows controls during takeover", "reveal", string.Empty),
            new("Page Up / Page Down    Move between result pages", Open, Search),
            new($"Ctrl+{Pin}    Pin or unpin a selected app", Open, Search),
            new($"Ctrl+{Group}    Show windows of the selected app", Open, Windows),
            new($"Ctrl+{Snap}    Choose a snap zone for the selected window", Open, Windows),
            new("Ctrl+Left / Ctrl+Right    Snap selected window to a side", Open, Windows),
            new("Ctrl+Up    Maximize selected window", Open, Windows),
            new("Ctrl+Up / Ctrl+Down    Reorder pinned apps", Open, Pins),
            new($"Ctrl+{Browser}    Open another file window", Open, Files),
            new($"Ctrl+Shift+{Browser}    Create a folder in the current directory", Open, Files),
            new("Alt+Up    Go to the parent folder", Open, Files),
            new("Alt+Enter    Properties of selected files", Open, Files),
            new($"Ctrl+{FileGestureBindings.Select}    Select all files", Open, Files),
            new($"Ctrl+Shift+{FileGestureBindings.Select}    Clear file selection", Open, Files),
            new($"Ctrl+{FileGestureBindings.Invert}    Invert file selection", Open, Files),
            new($"Ctrl+Shift+{FileGestureBindings.Invert}    Select files of the same type", Open, Files),
            new($"Ctrl+{FileGestureBindings.Copy}    Copy selected files", Open, Files),
            new($"Ctrl+Shift+{FileGestureBindings.Copy}    Copy selected file paths", Open, Files),
            new($"Ctrl+{FileGestureBindings.Cut}    Cut selected files", Open, Files),
            new($"Ctrl+{FileGestureBindings.Paste}    Paste files", Open, Files),
            new($"Ctrl+Shift+{FileGestureBindings.Paste}    Paste files from the Windows clipboard", Open, Files),
            new($"Alt+{Details}    Explorer    Toggle preview pane", BrowserVerb, string.Empty),
            new($"Alt+Shift+{Details}    Explorer    Toggle details pane", BrowserVerb, string.Empty),
        ];

        foreach (ref readonly var tab in ExplorerTabBindings.Commands)
        {
            AddMenu(rows, tab.Menu);
        }

        foreach (var view in ExplorerRows.MenuItems)
        {
            AddMenu(rows, view.Menu);
        }

        return [.. rows];
    }

    /// <summary>Reads the same key suffix as the native menu, skipping mouse-only commands.</summary>
    /// <param name="rows">Guide rows.</param>
    /// <param name="menu">Native label and optional tab-separated key.</param>
    private static void AddMenu(List<Tile> rows, string menu)
    {
        var split = menu.IndexOf('\t');
        if (split < 0)
        {
            return;
        }

        var label = menu[..split].Replace("&", string.Empty, StringComparison.Ordinal);
        rows.Add(new($"{menu[(split + 1)..]}    Explorer    {label}", BrowserVerb, string.Empty));
    }
}
