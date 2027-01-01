// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>Shared validation for UI, file editing and command line preferences.</summary>
public static class SettingsValidator
{
    /// <summary>Validates settings and reports the failing public field.</summary>
    /// <param name="settings">Preferences to validate.</param>
    /// <exception cref="ArgumentException">Thrown when <c>settings.SchemaVersion != 1</c>.</exception>
    /// <exception cref="ArgumentException">A field is invalid.</exception>
    public static void Validate(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.SchemaVersion != 1)
        {
            throw new ArgumentException("schemaVersion: unsupported settings schema.", nameof(settings));
        }

        if (!IsKnownTheme(settings.Theme))
        {
            throw new ArgumentException("theme: unknown preset.", nameof(settings));
        }

        ValidateEdge(settings.DockEdge, "dockEdge");
        ValidateEdge(settings.BarEdge, "barEdge");
        if (settings.WindowsSearch is not ("Box" or "Label" or "Icon" or "Hidden"))
        {
            throw new ArgumentException("windowsSearch must be Box, Label, Icon or Hidden.", nameof(settings));
        }

        if (settings.RevealShortcut != "Ctrl+Shift+F11")
        {
            throw new ArgumentException("revealShortcut: Ctrl+Shift+F11 must remain reachable.", nameof(settings));
        }

        ValidatePins(settings.Pins);
        ValidatePresentation(settings);
    }

    /// <summary>Checks whether a theme name is published.</summary>
    /// <param name="theme">The requested name.</param>
    /// <returns>Whether the name is supported.</returns>
    private static bool IsKnownTheme(string theme)
    {
        foreach (var name in ThemePresets.Names)
        {
            if (name == theme)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Validates layout and display choices.</summary>
    /// <param name="settings">Requested preferences.</param>
    /// <exception cref="ArgumentException">A presentation choice is invalid.</exception>
    private static void ValidatePresentation(UserSettings settings)
    {
        if (settings.Layout is not ("Balanced" or "Compact" or "Spacious"))
        {
            throw new ArgumentException("layout: expected Balanced, Compact or Spacious.", nameof(settings));
        }

        if (settings.Displays is not ("All" or "Primary" or "Active"))
        {
            throw new ArgumentException("displays: expected All, Primary or Active.", nameof(settings));
        }
    }

    /// <summary>Validates pinned identities.</summary>
    /// <param name="pins">Pinned application identities.</param>
    /// <exception cref="ArgumentException">The pins are invalid.</exception>
    private static void ValidatePins(string[] pins)
    {
        if (pins is null || pins.Length > 256)
        {
            throw new ArgumentException("pins: expected at most 256 identities.", nameof(pins));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pin in pins)
        {
            if (string.IsNullOrWhiteSpace(pin) || pin.Length > 4096 || !seen.Add(pin))
            {
                throw new ArgumentException("pins: identities must be nonempty, bounded and unique.", nameof(pins));
            }
        }
    }

    /// <summary>Validates a public screen edge.</summary>
    /// <param name="edge">Requested edge.</param>
    /// <param name="field">Public field name.</param>
    /// <exception cref="ArgumentException">The edge is unsupported.</exception>
    private static void ValidateEdge(string edge, string field)
    {
        if (edge is not ("top" or "bottom" or "left" or "right"))
        {
            throw new ArgumentException($"{field}: expected top, bottom, left or right.", nameof(edge));
        }
    }
}
