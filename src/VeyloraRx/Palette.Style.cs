// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Applies the selected visual language to commands and popup shapes.</summary>
internal sealed partial class Palette
{
    /// <summary>Outer corner for the floating style.</summary>
    private const int GlassCorner = 24;

    /// <summary>Inner corner for a pill-shaped button.</summary>
    private const int PillCorner = 18;

    /// <summary>Medium control radius.</summary>
    private const int SoftCorner = 6;

    /// <summary>Smallest rounded control radius.</summary>
    private const int FineCorner = 3;

    /// <summary>Gets the radius of the visible window and hit-test region.</summary>
    internal int OuterRadius => Scale(Family switch
    {
        ThemeFamily.Mac => GlassCorner,
        ThemeFamily.Windows => Gutter,
        ThemeFamily.Plasma => SoftCorner,
        _ => 0,
    });

    /// <summary>Gets the inside corner size for action buttons and selection.</summary>
    private int ControlRadius => Scale(Family switch
    {
        ThemeFamily.Mac => PillCorner,
        ThemeFamily.Windows => SoftCorner,
        ThemeFamily.Plasma => FineCorner,
        _ => Corner,
    });

    /// <summary>Gets the curvature of the selected item preview.</summary>
    private int PreviewRadius => Family == ThemeFamily.VeyloraRx ? Scale(Inset) : OuterRadius;

    /// <summary>Derives the supporting colours from the selected theme.</summary>
    /// <param name="dark">Whether the theme uses a dark background.</param>
    /// <returns>Secondary text, border, raised surface and selected fill.</returns>
    private (uint Muted, uint Line, uint Surface, uint Tint) Layers(bool dark)
    {
        const uint SecondaryStrength = 72;
        const uint BorderStrength = 19;
        const uint NightSurface = 6;
        const uint DaySurface = 68;
        const uint NightTint = 22;
        const uint DayTint = 12;
        return (
            Mix(Background, Foreground, SecondaryStrength),
            Mix(Background, Foreground, BorderStrength),
            Mix(Background, 0xFFFFFF, dark ? NightSurface : DaySurface),
            Mix(Background, Accent, dark ? NightTint : DayTint));
    }

    /// <summary>Draws the native edit surround and optional underlined focus cue.</summary>
    /// <param name="dc">Target device context.</param>
    /// <param name="bounds">Search box.</param>
    private void SearchField(nint dc, NativeRect bounds)
    {
        var radius = Family switch
        {
            ThemeFamily.Mac => (bounds.Bottom - bounds.Top) / Half,
            ThemeFamily.VeyloraRx => Scale(Gutter),
            _ => ControlRadius,
        };
        Round(dc, bounds, Surface, Line, radius);
        if (Family != ThemeFamily.Windows)
        {
            return;
        }

        var inset = Scale(DotSize);
        var stripe = Box(bounds.Left + inset, bounds.Bottom - Scale(Half), bounds.Right - inset, bounds.Bottom);
        Round(dc, stripe, Accent, Accent, Scale(Half));
    }

    /// <summary>Draws the family-specific selection indicator.</summary>
    /// <param name="dc">Target device context.</param>
    /// <param name="box">Selected row.</param>
    private void HighlightRow(nint dc, NativeRect box)
    {
        var outlined = Family is ThemeFamily.Plasma or ThemeFamily.VeyloraRx;
        Round(dc, box, Tint, outlined ? Accent : Tint, ControlRadius);
        if (Family != ThemeFamily.Windows)
        {
            return;
        }

        var inset = Scale(Padding);
        var stripe = Box(box.Left, box.Top + inset, box.Left + Scale(DotSize), box.Bottom - inset);
        Round(dc, stripe, Accent, Accent, Scale(Half));
    }
}
