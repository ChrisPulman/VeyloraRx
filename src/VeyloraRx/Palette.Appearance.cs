// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Renders the theme picker and its small desktop illustrations without image files.</summary>
internal sealed partial class Palette
{
    /// <summary>Preview sky blend percentage.</summary>
    private const int SkyStrength = 52;

    /// <summary>Preview shadow blend percentage.</summary>
    private const int ShadowStrength = 20;

    /// <summary>Preview line blend percentage.</summary>
    private const int LineStrength = 45;

    /// <summary>Preview faint blend percentage.</summary>
    private const int FaintStrength = 24;

    /// <summary>Preview icon blend percentage.</summary>
    private const int IconStrength = 55;

    /// <summary>Draws the area around the native gallery controls.</summary>
    /// <param name="dc">Panel device context.</param>
    /// <param name="grid">Scaled layout.</param>
    /// <param name="selected">Currently highlighted preset.</param>
    internal void Gallery(nint dc, in PanelGrid grid, int selected)
    {
        const int Caption = 58;
        const int LogoTop = 15;
        const int IconEnd = 42;
        var full = Box(0, 0, grid.Width, grid.Height);
        _ = FillRect(dc, in full, Brush);
        var left = grid.Search.Left;
        Brand(dc, left, Scale(LogoTop), Scale(BrandSize));
        var heading = Box(Scale(Caption), grid.Close.Top, grid.Desktops.Left, grid.Close.Bottom);
        Text(dc, "VeyloraRx appearance", heading, Heading, Foreground, SingleLine);
        SearchField(dc, grid.Search);
        Text(dc, TileText.Search, grid.Search with { Right = left + Scale(IconEnd) }, Symbols, Accent, Center);
        Text(dc, "Type to filter themes", grid.Search with { Right = grid.Input.Right }, Font, Muted, Right);
        var guide = Box(left, grid.Search.Bottom, grid.Search.Right, grid.Results.Top);
        Text(dc, "Desktop styles", guide, Strong, Foreground, SingleLine);
        Text(dc, "Automatic follows the Windows app colour mode", guide, Small, Muted, Right);
        var footer = Box(left, grid.Detail.Bottom, grid.Search.Right, grid.Height);
        Text(dc, "← ↑ ↓ →   Browse       Enter   Apply       Esc   Back", footer, Small, Muted, SingleLine);
        var description = ThemePresets.Family(Appearance.Choices[selected].Choice.Target) switch
        {
            ThemeFamily.Mac => "macOS 27   ·   Floating dock",
            ThemeFamily.Windows => LeftAligned ? "Windows 11   ·   Left-aligned apps" : "Windows 11   ·   Centred apps",
            ThemeFamily.Plasma => "Fedora 45 KDE Plasma   ·   Left-aligned apps",
            _ => "VeyloraRx   ·   Original desktop styles",
        };
        Text(dc, description, footer, Small, Muted, Right);
    }

    /// <summary>Draws one native theme button, keeping focus distinct from the applied choice.</summary>
    /// <param name="item">Native drawing request.</param>
    /// <param name="theme">Theme represented by the button.</param>
    /// <param name="active">Whether the theme is saved.</param>
    /// <param name="selected">Whether the keyboard cursor selects this theme.</param>
    internal void StyleButton(in DrawRequest item, Appearance theme, bool active, bool selected)
    {
        const uint FocusOrPressed = 0x11;
        var dc = item.Context;
        var bounds = item.Bounds;
        var ink = SystemDark ? theme.Night : theme.Day;
        var focused = selected || (item.State & FocusOrPressed) != 0;
        _ = FillRect(dc, in bounds, Brush);
        var edge = focused ? Accent : Line;
        var corner = Scale(Gutter);
        Round(dc, bounds, ink.Base, edge, corner);
        if (focused)
        {
            var inner = Box(1, 1, bounds.Right - 1, bounds.Bottom - 1);
            Round(dc, inner, ink.Base, edge, corner - 1);
        }

        var text = bounds with { Left = Scale(Gutter) };
        if (theme.Mode.Length == 0)
        {
            var dot = Scale(Gutter);
            var top = (bounds.Bottom - dot) / Half;
            Round(dc, Box(text.Left, top, text.Left + dot, top + dot), ink.Highlight, ink.Highlight, dot);
            text.Left += dot + Scale(Padding);
            Text(dc, theme.Title, text, Small, ink.Ink, SingleLine);
        }
        else
        {
            StyleLabel(dc, text, theme, ink);
        }

        if (!active)
        {
            return;
        }

        var mark = theme.Mode.Length == 0
            ? Box(Scale(Padding), (bounds.Bottom - Scale(HeadingSize)) / Half, Scale(Padding + HeadingSize), (bounds.Bottom + Scale(HeadingSize)) / Half)
            : Box(bounds.Right - Scale(BrandSize), Scale(DotSize), bounds.Right - Scale(DotSize), Scale(BrandSize));
        Round(dc, mark, ink.Highlight, ink.Highlight, corner);
        Text(dc, "\uE73E", mark, Symbols, ink.Base, Center);
    }

    /// <summary>Chooses the preview panel edge gap.</summary>
    /// <param name="family">Preview family.</param>
    /// <returns>Horizontal inset.</returns>
    private static int MiniatureMargin(ThemeFamily family)
    {
        const int Compact = 22;
        const int Floating = 4;
        return family switch
        {
            ThemeFamily.Windows => 0,
            ThemeFamily.Mac => Compact,
            _ => Floating,
        };
    }

    /// <summary>Paints a family title, mode and a miniature window on its desktop.</summary>
    /// <param name="dc">Button device context.</param>
    /// <param name="bounds">Text bounds.</param>
    /// <param name="theme">Theme to illustrate.</param>
    /// <param name="ink">Resolved button colours.</param>
    private void StyleLabel(nint dc, NativeRect bounds, Appearance theme, Appearance.Swatches ink)
    {
        const int LabelWeight = 78;
        const int Fifths = 5;
        const int MaxWidth = 104;
        const int MaxHeight = 66;
        var family = ThemePresets.Family(theme.Choice.Target);
        var width = Math.Min(Scale(MaxWidth), (bounds.Right - bounds.Left) * Half / Fifths);
        var height = Math.Min(Scale(MaxHeight), bounds.Bottom - Scale(Inset));
        var top = (bounds.Bottom - height) / Half;
        var art = Box(bounds.Right - width - Scale(Gutter), top, bounds.Right - Scale(Gutter), top + height);
        Miniature(dc, art, family, ink);
        var middle = bounds.Bottom / Half;
        var label = family == ThemeFamily.Plasma ? "KDE Plasma" : theme.Title;
        Text(dc, label, bounds with { Bottom = middle + Scale(DotSize), Top = middle - Scale(TileSize), Right = art.Left }, Strong, ink.Ink, SingleLine);
        var lower = bounds with { Top = middle, Bottom = middle + Scale(BrandSize), Right = art.Left };
        var dot = Scale(Padding);
        var y = (lower.Top + lower.Bottom - dot) / Half;
        Round(dc, Box(lower.Left, y, lower.Left + dot, y + dot), ink.Highlight, ink.Highlight, dot);
        lower.Left += Scale(Inset);
        Text(dc, theme.Mode, lower, Small, Mix(ink.Base, ink.Ink, LabelWeight), SingleLine);
    }

    /// <summary>Draws a desktop at a fixed aspect-independent scale using only stock GDI objects.</summary>
    /// <param name="dc">Target device context.</param>
    /// <param name="area">Illustration bounds.</param>
    /// <param name="family">Window and dock shape.</param>
    /// <param name="ink">Preview colours.</param>
    private void Miniature(nint dc, NativeRect area, ThemeFamily family, Appearance.Swatches ink)
    {
        const int Units = 100;
        const int DockTop = 80;
        const int WideEdge = 4;
        const int AppSpan = 40;
        const int Slot = 11;
        const int IconTop = 83;
        const int IconWidth = 7;
        const int IconBottom = 93;
        const int StatusStart = 73;
        const int StatusEnd = 90;
        const int WindowLeft = 17;
        const int WindowTop = 22;
        const int WindowRight = 79;
        const int WindowBottom = 72;
        const int RowLeft = 22;
        const int RowTop = 31;
        const int RowHeight = 6;
        const int RowStep = 13;
        const int HeadingEnd = 44;
        const int TextEnd = 71;
        const int LastEnd = 59;
        int X(int x) => area.Left + ((area.Right - area.Left) * x / Units);
        int Y(int y) => area.Top + ((area.Bottom - area.Top) * y / Units);
        void Block(int x, int y, int right, int bottom, uint color, int radius) =>
            Round(dc, Box(X(x), Y(y), X(right), Y(bottom)), color, color, Scale(radius));
        var corner = family == ThemeFamily.Plasma ? 1 : DotSize;
        var mac = family == ThemeFamily.Mac;
        var windows = family == ThemeFamily.Windows;
        var sky = Mix(ink.Base, ink.Highlight, SkyStrength);
        Round(dc, area, sky, sky, Scale(Padding));
        if (mac)
        {
            Block(0, 0, Units, RowStep, ink.Base, 0);
            Block(WideEdge, WideEdge, Slot, RowStep - WideEdge, ink.Ink, 1);
            Block(RowLeft, WideEdge, RowLeft + IconWidth, RowStep - WideEdge, ink.Ink, 1);
            Block(StatusStart, WideEdge, StatusEnd, RowStep - WideEdge, ink.Ink, 1);
        }

        Block(WindowLeft + Half, WindowTop + Half, WindowRight + Half, WindowBottom + DotSize, Mix(sky, ink.Ink, ShadowStrength), corner);
        Block(WindowLeft, WindowTop, WindowRight, WindowBottom, ink.Base, corner);
        Block(RowLeft, RowTop, HeadingEnd, RowTop + RowHeight, ink.Highlight, 1);
        Block(RowLeft, RowTop + RowStep, TextEnd, RowTop + RowStep + RowHeight, Mix(ink.Base, ink.Ink, LineStrength), 1);
        Block(RowLeft, RowTop + (Half * RowStep), LastEnd, RowTop + (Half * RowStep) + RowHeight, Mix(ink.Base, ink.Ink, FaintStrength), 1);
        var margin = MiniatureMargin(family);
        Block(margin, DockTop, Units - margin, windows ? Units : Units - WideEdge, ink.Base, windows ? 0 : corner);
        if (!mac)
        {
            Block(StatusStart + WideEdge, IconTop + WideEdge, StatusEnd + WideEdge, IconBottom - Half, ink.Ink, 1);
        }

        var start = MiniatureStart(family);
        for (var i = start; i < start + AppSpan; i += Slot)
        {
            var color = i == start ? ink.Highlight : Mix(ink.Base, ink.Ink, IconStrength);
            Block(i, IconTop, i + IconWidth, IconBottom, color, corner);
        }
    }

    /// <summary>Positions miniature application groups using the gallery preference.</summary>
    /// <param name="family">Preview family.</param>
    /// <returns>Start of the icon group.</returns>
    private int MiniatureStart(ThemeFamily family)
    {
        const int LeftStart = 9;
        const int CenterStart = 30;
        return family == ThemeFamily.Plasma || (family == ThemeFamily.Windows && LeftAligned) ? LeftStart : CenterStart;
    }
}
