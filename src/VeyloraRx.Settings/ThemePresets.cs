// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>Named compiled theme presets.</summary>
public static class ThemePresets
{
    /// <summary>Gets supported preset names.</summary>
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly([
        "System", "Light", "Dark", "Midnight", "HighContrast",
        "Windows11", "Windows11Light", "Windows11Dark",
        "macOS27", "macOS27Light", "macOS27Dark",
        "Plasma45", "Plasma45Light", "Plasma45Dark"]);

    /// <summary>Gets the visual family associated with a preset.</summary>
    /// <param name="name">Preset name.</param>
    /// <returns>The preset family, or VeyloraRx for legacy and unrecognized names.</returns>
    public static ThemeFamily Family(string name) => name switch
    {
        "Windows11" or "Windows11Light" or "Windows11Dark" => ThemeFamily.Windows,
        "macOS27" or "macOS27Light" or "macOS27Dark" => ThemeFamily.Mac,
        "Plasma45" or "Plasma45Light" or "Plasma45Dark" => ThemeFamily.Plasma,
        _ => ThemeFamily.VeyloraRx,
    };

    /// <summary>Resolves a named preset into opaque sRGB colors.</summary>
    /// <param name="name">Validated preset name.</param>
    /// <param name="systemDark">Whether Windows currently uses dark mode.</param>
    /// <returns>Compiled palette tokens.</returns>
    /// <exception cref="ArgumentException">The preset is unknown.</exception>
    public static ThemePalette Resolve(string name, bool systemDark) => name switch
    {
        "System" => Resolve(systemDark ? "Dark" : "Light", systemDark),
        "Light" => new("#F5F5F5", "#151515", "#0067C0"),
        "Dark" => new("#202020", "#FAFAFA", "#60CDFF"),
        "Midnight" => new("#101827", "#E6EDF7", "#A5B4FC"),
        "HighContrast" => new("#000000", "#FFFFFF", "#FFFF00"),
        "Windows11" => Resolve(systemDark ? "Windows11Dark" : "Windows11Light", systemDark),
        "Windows11Light" => new("#F3F6FC", "#182335", "#005FB8"),
        "Windows11Dark" => new("#20242C", "#F4F7FD", "#65BFFF"),
        "macOS27" => Resolve(systemDark ? "macOS27Dark" : "macOS27Light", systemDark),
        "macOS27Light" => new("#F5F3FC", "#241D36", "#6441C1"),
        "macOS27Dark" => new("#1B1926", "#FAF7FF", "#BEA3FF"),
        "Plasma45" => Resolve(systemDark ? "Plasma45Dark" : "Plasma45Light", systemDark),
        "Plasma45Light" => new("#EFF1F4", "#23262B", "#00679C"),
        "Plasma45Dark" => new("#23262B", "#EFF3F7", "#49BCFF"),
        _ => throw new ArgumentException("theme: unknown preset.", nameof(name)),
    };
}
