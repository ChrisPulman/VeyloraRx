// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Defines a virtual list presentation and the next View button choice.</summary>
/// <param name="height">Logical row height at 96 DPI.</param>
/// <param name="caption">Native accessible button name.</param>
/// <param name="glyph">Fluent symbol shown on the toolbar.</param>
/// <param name="large">Reserve the larger application icon gutter.</param>
/// <param name="wide">Give the filename the full row.</param>
[System.Diagnostics.DebuggerDisplay("{Caption,nq}")]
internal sealed class ExplorerRows(int height, string caption, string glyph, bool large = false, bool wide = false)
{
    /// <summary>Standard metadata columns.</summary>
    internal static readonly ExplorerRows Details = new(38, "View (Details)", "\uE8FD");

    /// <summary>Dense metadata columns.</summary>
    internal static readonly ExplorerRows Compact = new(30, "View (Compact)", "\uE8BC");

    /// <summary>Metadata columns and full path.</summary>
    internal static readonly ExplorerRows Content = new(62, "View (Content)", "\uE8A5", large: true);

    /// <summary>Single-line filenames.</summary>
    internal static readonly ExplorerRows List = new(34, "View (List)", "\uEA37", wide: true);

    /// <summary>Full-width filenames with a metadata subtitle.</summary>
    internal static readonly ExplorerRows Tiles = new(74, "View (Tiles)", "\uECA5", large: true, wide: true);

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
    internal ExplorerRows Next => this switch
    {
        _ when this == Details => Compact,
        _ when this == Compact => Content,
        _ when this == Content => List,
        _ when this == List => Tiles,
        _ => Details,
    };

    /// <summary>Gets the previous presentation in the View cycle.</summary>
    internal ExplorerRows Previous => this switch
    {
        _ when this == Details => Tiles,
        _ when this == Compact => Details,
        _ when this == Content => Compact,
        _ when this == List => Content,
        _ => List,
    };
}
