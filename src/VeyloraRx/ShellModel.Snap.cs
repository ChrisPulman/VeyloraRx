// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Projects work-area choices for a captured window identity.</summary>
internal sealed partial class ShellModel
{
    /// <summary>Distinguishes single-window placement from arranging a workspace.</summary>
    internal const string SnapVerb = "snap";

    /// <summary>Shares the ten filterable options across sessions.</summary>
    private static readonly (string Title, SnapZone Zone)[] SnapChoices =
    [
        ("Left half", SnapZone.Left),
        ("Right half", SnapZone.Right),
        ("Top left", SnapZone.TopLeft),
        ("Top right", SnapZone.TopRight),
        ("Bottom left", SnapZone.BottomLeft),
        ("Bottom right", SnapZone.BottomRight),
        ("Left third", SnapZone.LeftThird),
        ("Centre third", SnapZone.CenterThird),
        ("Right third", SnapZone.RightThird),
        ("Fill work area", SnapZone.Fill),
    ];

    /// <summary>Gets or sets the selected window independently of catalogue reordering.</summary>
    internal WindowItem? SnapTarget { get; set; }

    /// <summary>Builds the picker using the original window snapshot for every zone.</summary>
    /// <param name="query">Filter for the names of zones.</param>
    private void AddZones(string query)
    {
        if (SnapTarget is not { } target)
        {
            return;
        }

        foreach (var choice in SnapChoices)
        {
            Add(new(choice.Title, SnapVerb, target.Title) { Window = target, Zone = choice.Zone }, query);
        }
    }
}
