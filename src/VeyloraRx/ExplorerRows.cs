// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Defines a virtual list presentation and the next View button choice.</summary>
/// <param name="command">Native command in toolbar cycling order.</param>
/// <param name="menu">Menu label and optional keyboard hint.</param>
/// <param name="height">Logical row height at 96 DPI.</param>
/// <param name="caption">Native accessible button name.</param>
/// <param name="glyph">Fluent symbol shown on the toolbar.</param>
/// <param name="large">Reserve the larger application icon gutter.</param>
/// <param name="wide">Give the filename the full row.</param>
[System.Diagnostics.DebuggerDisplay("{Caption,nq}")]
internal sealed class ExplorerRows(int command, (string Label, string Digit) menu, int height, string caption, string glyph, bool large = false, bool wide = false)
{
    /// <summary>Standard metadata columns.</summary>
    internal static readonly ExplorerRows Details = new(Desktop.ViewDetails, ("&Details", "6"), 38, "View (Details)", "\uE8FD");

    /// <summary>Dense metadata columns.</summary>
    internal static readonly ExplorerRows Compact = new(Desktop.ViewCompact, ("&Compact", string.Empty), 30, "View (Compact)", "\uE8BC");

    /// <summary>Metadata columns and full path.</summary>
    internal static readonly ExplorerRows Content = new(Desktop.ViewContent, ("Co&ntent", "8"), 62, "View (Content)", "\uE8A5", large: true);

    /// <summary>Single-line filenames.</summary>
    internal static readonly ExplorerRows List = new(Desktop.ViewList, ("&List", "5"), 34, "View (List)", "\uEA37", wide: true);

    /// <summary>Full-width filenames with a metadata subtitle.</summary>
    internal static readonly ExplorerRows Tiles = new(Desktop.ViewTiles, ("&Tiles", "7"), 74, "View (Tiles)", "\uECA5", large: true, wide: true);

    /// <summary>Indexes layouts by contiguous native command identifier.</summary>
    private static readonly ExplorerRows[] Cycle = [Details, Compact, Content, List, Tiles];

    /// <summary>Orders the View menu independently of toolbar cycling.</summary>
    private static readonly ExplorerRows[] Choices = [List, Details, Tiles, Content, Compact];

    /// <summary>Gets all menu entries without creating an enumerator object.</summary>
    internal static ReadOnlySpan<ExplorerRows> MenuItems => Choices;

    /// <summary>Gets the command returned by the native popup.</summary>
    internal int Command => command;

    /// <summary>Gets the native menu label.</summary>
    internal string Menu { get; } = menu.Digit.Length == 0 ? menu.Label : $"{menu.Label}\tCtrl+Shift+{menu.Digit}";

    /// <summary>Gets the unscaled row height.</summary>
    internal int Height => height;

    /// <summary>Gets the accessible button name.</summary>
    internal string Caption => caption;

    /// <summary>Gets the view symbol.</summary>
    internal string Glyph => glyph;

    /// <summary>Gets a value indicating whether to use larger icons.</summary>
    internal bool Large => large;

    /// <summary>Gets a value indicating whether to span the metadata columns.</summary>
    internal bool Wide => wide;

    /// <summary>Gets the next presentation in the View cycle.</summary>
    internal ExplorerRows Next => Cycle[(command - Desktop.ViewDetails + 1) % Cycle.Length];

    /// <summary>Gets the previous presentation in the View cycle.</summary>
    internal ExplorerRows Previous => Cycle[(command - Desktop.ViewDetails + Cycle.Length - 1) % Cycle.Length];

    /// <summary>Gets the assigned virtual key or a sentinel for a menu-only view.</summary>
    private int Key { get; } = menu.Digit.Length == 0 ? -1 : menu.Digit[0];

    /// <summary>Looks up a validated native menu command.</summary>
    /// <param name="id">Command in the contiguous view range.</param>
    /// <returns>The layout selected by the menu.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ExplorerRows FromCommand(int id) => Cycle[id - Desktop.ViewDetails];

    /// <summary>Matches a digit to the shortcut shown in the native View menu.</summary>
    /// <param name="key">Virtual key pressed with Control and Shift.</param>
    /// <returns>The requested layout or null for an unassigned key.</returns>
    internal static ExplorerRows? FromKey(int key)
    {
        foreach (var item in Choices)
        {
            if (item.Key == key)
            {
                return item;
            }
        }

        return null;
    }
}
