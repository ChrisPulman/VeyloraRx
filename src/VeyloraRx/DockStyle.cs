// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;

namespace VeyloraRx;

/// <summary>Logical measurements for the compact desktop docks.</summary>
/// <param name="Tile">Application button width.</param>
/// <param name="Height">Minimum dock height.</param>
/// <param name="Padding">Outer content inset.</param>
/// <param name="Radius">Window corner radius.</param>
/// <param name="Icon">Application icon size.</param>
internal readonly record struct DockStyle(int Tile, int Height, int Padding, int Radius, int Icon)
{
    /// <summary>Counts the always-accessible window, workspace, pins and shelf shortcuts.</summary>
    internal const int Commands = 4;

    /// <summary>Separates the dock from the monitor edge.</summary>
    internal const int Edge = 8;

    /// <summary>Windows task tile width.</summary>
    private const int WindowsTile = 44;

    /// <summary>Windows edge panel height.</summary>
    private const int WindowsHeight = 48;

    /// <summary>Windows content inset.</summary>
    private const int WindowsPadding = 8;

    /// <summary>Windows outer rounding.</summary>
    private const int WindowsRadius = 0;

    /// <summary>Standard desktop icon size.</summary>
    private const int DesktopIcon = 32;

    /// <summary>Windows taskbar icons measured at standard scale.</summary>
    private const int WindowsIcon = 24;

    /// <summary>Mac task tile width.</summary>
    private const int MacTile = 58;

    /// <summary>Mac floating dock height.</summary>
    private const int MacHeight = 76;

    /// <summary>Mac content inset.</summary>
    private const int MacPadding = 10;

    /// <summary>Mac outer rounding.</summary>
    private const int MacRadius = 22;

    /// <summary>Mac application icon size.</summary>
    private const int MacIcon = 48;

    /// <summary>Plasma task tile width.</summary>
    private const int PlasmaTile = 46;

    /// <summary>Plasma floating dock height.</summary>
    private const int PlasmaHeight = 48;

    /// <summary>Plasma content inset.</summary>
    private const int PlasmaPadding = 4;

    /// <summary>Plasma outer rounding.</summary>
    private const int PlasmaRadius = 10;

    /// <summary>Opposite content edges.</summary>
    private const int Twice = 2;

    /// <summary>Gets the monitor inset for floating docks and edge-aligned taskbars.</summary>
    internal int Inset => Radius == 0 ? 0 : Edge;

    /// <summary>Chooses the silhouette and icon scale for a desktop family.</summary>
    /// <param name="family">Selected desktop family.</param>
    /// <returns>Logical dock measurements.</returns>
    internal static DockStyle For(ThemeFamily family) => family switch
    {
        ThemeFamily.Mac => new(MacTile, MacHeight, MacPadding, MacRadius, MacIcon),
        ThemeFamily.Plasma => new(PlasmaTile, PlasmaHeight, PlasmaPadding, PlasmaRadius, DesktopIcon),
        _ => new(WindowsTile, WindowsHeight, WindowsPadding, WindowsRadius, WindowsIcon),
    };

    /// <summary>Fits tasks to the complete monitor width before compacting the visible dock.</summary>
    /// <param name="width">Usable screen width in device pixels.</param>
    /// <param name="tile">Scaled tile width.</param>
    /// <param name="padding">Scaled outer content padding.</param>
    /// <returns>Available task positions, bounded by the reusable native controls.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Capacity(int width, int tile, int padding) =>
        Math.Clamp(((width - (padding * Twice)) / tile) - Commands, 0, DisplayStrip.Capacity);

    /// <summary>Counts projected applications without counting hidden reusable controls.</summary>
    /// <param name="entries">Current projected dock entries.</param>
    /// <returns>Populated task count.</returns>
    internal static int Populated(ReadOnlySpan<DockEntry> entries)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (entry != default)
            {
                count++;
            }
        }

        return count;
    }
}
