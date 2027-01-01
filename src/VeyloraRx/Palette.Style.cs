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
    private const int GlassCorner = 18;

    /// <summary>Inner corner for a pill-shaped button.</summary>
    private const int PillCorner = 18;

    /// <summary>Medium control radius.</summary>
    private const int SoftCorner = 6;

    /// <summary>Smallest rounded control radius.</summary>
    private const int FineCorner = 5;

    /// <summary>Gets the radius of the visible window and hit-test region.</summary>
    internal int OuterRadius => Scale(Family switch
    {
        ThemeFamily.Mac => GlassCorner,
        ThemeFamily.Windows => Padding,
        ThemeFamily.Plasma => SoftCorner,
        _ => 0,
    });

    /// <summary>Gets the inside corner size for action buttons and selection.</summary>
    private int ControlRadius => Scale(Family switch
    {
        ThemeFamily.Mac => PillCorner,
        ThemeFamily.Windows => DotSize,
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
        const uint MacBorder = 31;
        const uint MacNight = 12;
        const uint PlasmaTint = 28;
        var glass = Family == ThemeFamily.Mac;
        var tint = dark ? NightTint : DayTint;
        if (Family == ThemeFamily.Plasma)
        {
            tint = PlasmaTint;
        }

        var raised = glass ? MacNight : NightSurface;
        return (
            Mix(Background, Foreground, SecondaryStrength),
            Mix(Background, Foreground, glass ? MacBorder : BorderStrength),
            Mix(Background, 0xFFFFFF, dark ? raised : DaySurface),
            Mix(Background, Accent, tint));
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
        if (Family == ThemeFamily.Mac)
        {
            GlassRim(dc, bounds, Surface, radius);
            return;
        }

        Round(dc, bounds, Surface, Line, radius);
        if (Family != ThemeFamily.Windows)
        {
            return;
        }

        var inset = Scale(DotSize);
        var stripe = Box(bounds.Left + inset, bounds.Bottom - Scale(Half), bounds.Right - inset, bounds.Bottom);
        Round(dc, stripe, Accent, Accent, Scale(Half));
    }

    /// <summary>Frames a tinted surface with a bright upper lip and darker outer keyline.</summary>
    /// <param name="dc">Target device context.</param>
    /// <param name="box">Surface bounds.</param>
    /// <param name="fill">Interior colour.</param>
    /// <param name="radius">Scaled corner radius.</param>
    private void GlassRim(nint dc, NativeRect box, uint fill, int radius)
    {
        const uint Glint = 38;
        Round(dc, box, fill, Line, radius);
        var inset = Scale(1);
        var inside = Box(box.Left + inset, box.Top + inset, box.Right - inset, box.Bottom - inset);
        Round(dc, inside, fill, Mix(fill, 0xFFFFFF, Glint), radius - inset);
        Round(dc, inside with { Top = inside.Top + inset }, fill, fill, radius - inset);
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
