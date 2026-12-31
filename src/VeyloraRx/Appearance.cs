// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;

namespace VeyloraRx;

/// <summary>Shares precomputed theme labels and preview colours across displays and paint calls.</summary>
internal sealed class Appearance
{
    /// <summary>Number of desktop styles per gallery row.</summary>
    internal const int Columns = 3;

    /// <summary>Number of style and brightness combinations before the original presets.</summary>
    internal const int Featured = Columns * Columns;

    /// <summary>Number of original presets.</summary>
    internal const int Classic = 5;

    /// <summary>Label for automatic brightness.</summary>
    private const string Auto = "Automatic";

    /// <summary>Label for light surfaces.</summary>
    private const string Light = "Light";

    /// <summary>Label for dark surfaces.</summary>
    private const string Dark = "Dark";

    /// <summary>Windows-style caption.</summary>
    private const string Windows = "Windows 11";

    /// <summary>Mac-style caption.</summary>
    private const string Mac = "macOS 27";

    /// <summary>Plasma-style caption.</summary>
    private const string Plasma = "Fedora 45 KDE Plasma";

    /// <summary>Initializes a new instance of the <see cref="Appearance"/> class.</summary>
    /// <param name="id">Persisted settings key.</param>
    /// <param name="title">Desktop style or classic name.</param>
    /// <param name="mode">Brightness choice.</param>
    private Appearance(string id, string title, string mode = "")
    {
        Title = title;
        Mode = mode;
        var label = mode.Length == 0 ? title : $"{title}   ·   {mode}";
        Choice = new(label, "theme", id);
        Applied = Choice with { Title = $"{label}    ✓" };
        Day = Swatches.Resolve(id, false);
        Night = Swatches.Resolve(id, true);
    }

    /// <summary>Gets the grid in reading order with the classic presets last.</summary>
    internal static ReadOnlySpan<Appearance> Choices => Entries;

    /// <summary>Gets the family label.</summary>
    internal string Title { get; }

    /// <summary>Gets the brightness label.</summary>
    internal string Mode { get; }

    /// <summary>Gets the command used by search, settings and the gallery.</summary>
    internal Tile Choice { get; }

    /// <summary>Gets the command marked as current.</summary>
    internal Tile Applied { get; }

    /// <summary>Gets the colours when Windows uses light applications.</summary>
    internal Swatches Day { get; }

    /// <summary>Gets the colours when Windows uses dark applications.</summary>
    internal Swatches Night { get; }

    /// <summary>Gets the fixed set of theme commands.</summary>
    private static Appearance[] Entries { get; } =
    [
        new("Windows11", Windows, Auto), new("macOS27", Mac, Auto), new("Plasma45", Plasma, Auto),
        new("Windows11Light", Windows, Light), new("macOS27Light", Mac, Light), new("Plasma45Light", Plasma, Light),
        new("Windows11Dark", Windows, Dark), new("macOS27Dark", Mac, Dark), new("Plasma45Dark", Plasma, Dark),
        new("System", "System"), new(Light, Light), new(Dark, Dark), new("Midnight", "Midnight"), new("HighContrast", "High contrast"),
    ];

    /// <summary>Colour samples stored in the native drawing format.</summary>
    /// <param name="Base">Background colour.</param>
    /// <param name="Ink">Text colour.</param>
    /// <param name="Highlight">Accent colour.</param>
    internal readonly record struct Swatches(uint Base, uint Ink, uint Highlight)
    {
        /// <summary>Converts a preset once outside the paint path.</summary>
        /// <param name="id">Settings name.</param>
        /// <param name="dark">Windows preference.</param>
        /// <returns>Native colours.</returns>
        internal static Swatches Resolve(string id, bool dark)
        {
            var source = ThemePresets.Resolve(id, dark);
            return new(Palette.Color(source.Background), Palette.Color(source.Foreground), Palette.Color(source.Accent));
        }
    }
}
