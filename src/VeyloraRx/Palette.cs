// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Microsoft.Win32;
using VeyloraRx.Core;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;
using static VeyloraRx.PanelGrid;

namespace VeyloraRx;

/// <summary>Owns the GDI resources for a single DPI and palette.</summary>
internal sealed partial class Palette : IDisposable
{
    /// <summary>Shared application icon resource.</summary>
    private const int ApplicationIcon = 32_512;

    /// <summary>Defines the text size.</summary>
    private const int TextSize = 15;

    /// <summary>Standard Fluent body size.</summary>
    private const int FluentBody = 14;

    /// <summary>Defines the regular.</summary>
    private const int Regular = 400;

    /// <summary>Defines the semibold.</summary>
    private const int Semibold = 600;

    /// <summary>Defines the small size.</summary>
    private const int SmallSize = 13;

    /// <summary>Defines the query size.</summary>
    private const int QuerySize = 19;

    /// <summary>Defines the heading size.</summary>
    private const int HeadingSize = 21;

    /// <summary>Defines the icon size.</summary>
    private const int IconSize = 17;

    /// <summary>Defines the feature size.</summary>
    private const int FeatureSize = 34;

    /// <summary>Defines the half.</summary>
    private const int Half = 2;

    /// <summary>Defines the padding.</summary>
    private const int Padding = 8;

    /// <summary>Defines the gutter.</summary>
    private const int Gutter = 12;

    /// <summary>Defines the inset.</summary>
    private const int Inset = 16;

    /// <summary>Defines the tile size.</summary>
    private const int TileSize = 30;

    /// <summary>Defines the dot size.</summary>
    private const int DotSize = 4;

    /// <summary>Defines the brand size.</summary>
    private const int BrandSize = 26;

    /// <summary>The application mark supplies the initial V when painting the wordmark.</summary>
    private const string BrandLetters = "eyloraRx";

    /// <summary>Defines the tag space.</summary>
    private const int TagSpace = 112;

    /// <summary>Defines the inline icon.</summary>
    private const int InlineIcon = 24;

    /// <summary>Defines the corner.</summary>
    private const int Corner = 10;

    /// <summary>Defines the single line.</summary>
    private const uint SingleLine = 0x20 | 0x04 | 0x8000 | 0x800;

    /// <summary>Shorten long paths in the middle to keep the destination visible.</summary>
    private const uint PathEllipsis = 0x4000;

    /// <summary>Defines the center.</summary>
    private const uint Center = SingleLine | 1;

    /// <summary>Defines the right.</summary>
    private const uint Right = SingleLine | 2;

    /// <summary>Defines the clear type.</summary>
    private const int ClearType = 5;

    /// <summary>Tracks the dpi.</summary>
    private readonly int _dpi;

    /// <summary>Tracks the disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="Palette"/> class.</summary>
    /// <param name="theme">The theme.</param>
    /// <param name="dpi">The dpi.</param>
    internal Palette(string theme, int dpi)
        : this(theme, dpi, IsDark(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Palette"/> class with a sampled theme preference.</summary>
    /// <param name="theme">Persisted theme name.</param>
    /// <param name="dpi">Logical DPI of the display.</param>
    /// <param name="systemDark">Whether Windows uses dark applications.</param>
    internal Palette(string theme, int dpi, bool systemDark)
    {
        _dpi = dpi;
        Icon = LoadIcon(GetModuleHandle(0), ApplicationIcon);
        SystemDark = systemDark;
        Family = ThemePresets.Family(theme);
        var colors = ThemePresets.Resolve(theme, SystemDark);
        var dark = colors.Background[1] < '8';
        uint Swatch(string light, string night) => Color(dark ? night : light);
        SyncError = Swatch("#B82032", "#FF858D");
        SyncBlue = Swatch("#0068AF", "#62B9FF");
        SyncGreen = Swatch("#007542", "#60D78E");
        Background = Color(colors.Background);
        Foreground = Color(colors.Foreground);
        Accent = Color(colors.Accent);
        if (theme == "HighContrast")
        {
            Muted = Foreground;
            Line = Foreground;
            Iris = Foreground;
            Gold = Foreground;
            (SyncBlue, SyncGreen, SyncError) = (Foreground, Foreground, Foreground);
            Surface = Background;
            Tint = Background;
        }
        else if (Family != ThemeFamily.VeyloraRx)
        {
            (Muted, Line, Surface, Tint) = Layers(dark);
            Iris = Swatch("#6946AD", "#D0B7FF");
            Gold = Swatch("#914509", "#FFCB98");
        }
        else
        {
            Muted = Swatch("#526784", "#A4B4CB");
            Line = Swatch("#D5DFEB", "#303E55");
            Surface = Swatch("#F1F5FB", "#1A2434");
            Tint = Swatch("#E0EFFF", "#223B4B");
            Iris = Swatch("#634FD1", "#B3B7FF");
            Gold = Swatch("#A24B0B", "#F6C88B");
        }

        Brush = CreateSolidBrush(Background);
        Field = CreateSolidBrush(Surface);
        var body = Family == ThemeFamily.Windows ? FluentBody : TextSize;
        Font = FontFor(body, Regular);
        Strong = FontFor(body, Semibold);
        Small = FontFor(SmallSize, Regular);
        SearchFont = FontFor(QuerySize, Regular);
        Heading = FontFor(HeadingSize, Semibold);
        Symbols = SymbolFont(IconSize);
        Feature = SymbolFont(FeatureSize);
    }

    /// <summary>Gets the family used to arrange and draw this surface.</summary>
    internal ThemeFamily Family { get; }

    /// <summary>Gets or sets the Windows taskbar preference sampled when rebuilding display resources.</summary>
    internal bool LeftAligned { get; set; }

    /// <summary>Gets or sets the search style for Windows panels.</summary>
    internal string WindowsSearch { get; set; } = "Box";

    /// <summary>Gets the Windows preference sampled when the palette was created.</summary>
    internal bool SystemDark { get; }

    /// <summary>Gets the module-owned VeyloraRx icon.</summary>
    internal nint Icon { get; }

    /// <summary>Gets the background.</summary>
    internal uint Background { get; }

    /// <summary>Gets the foreground.</summary>
    internal uint Foreground { get; }

    /// <summary>Gets the accent.</summary>
    internal uint Accent { get; }

    /// <summary>Gets the font.</summary>
    internal nint Font { get; }

    /// <summary>Gets the strong.</summary>
    internal nint Strong { get; }

    /// <summary>Gets the brush.</summary>
    internal nint Brush { get; }

    /// <summary>Gets the line.</summary>
    internal uint Line { get; }

    /// <summary>Gets the search font.</summary>
    internal nint SearchFont { get; }

    /// <summary>Gets the surface.</summary>
    internal uint Surface { get; }

    /// <summary>Gets the muted.</summary>
    internal uint Muted { get; }

    /// <summary>Gets the tint.</summary>
    internal uint Tint { get; }

    /// <summary>Gets the iris.</summary>
    private uint Iris { get; }

    /// <summary>Gets the gold.</summary>
    private uint Gold { get; }

    /// <summary>Gets the transfer and cloud colour.</summary>
    private uint SyncBlue { get; }

    /// <summary>Gets the availability colour.</summary>
    private uint SyncGreen { get; }

    /// <summary>Gets the error colour.</summary>
    private uint SyncError { get; }

    /// <summary>Gets the small.</summary>
    private nint Small { get; }

    /// <summary>Gets the heading.</summary>
    private nint Heading { get; }

    /// <summary>Gets the symbols.</summary>
    private nint Symbols { get; }

    /// <summary>Gets the feature.</summary>
    private nint Feature { get; }

    /// <summary>Gets the field.</summary>
    private nint Field { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _frame?.Dispose();
        _ = DeleteObject(Brush);
        _ = DeleteObject(Field);
        _ = DeleteObject(Small);
        _ = DeleteObject(SearchFont);
        _ = DeleteObject(Heading);
        _ = DeleteObject(Symbols);
        _ = DeleteObject(Feature);
        _ = DeleteObject(Font);
        _ = DeleteObject(Strong);
    }

    /// <summary>Detects the Windows dark preference, accepting only the integer registry value.</summary>
    /// <param name="value">Current AppsUseLightTheme value.</param>
    /// <returns>Whether Windows prefers dark applications.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsDark(object? value) => value is 0;

    /// <summary>Blends two COLORREF values using a percentage of the second colour.</summary>
    /// <param name="first">Base colour.</param>
    /// <param name="second">Overlaid colour.</param>
    /// <param name="percent">Percentage of the overlay.</param>
    /// <returns>The composite colour.</returns>
    internal static uint Mix(uint first, uint second, uint percent)
    {
        const uint Full = 100;
        const int Channel = 8;
        uint Blend(int shift) => (((first >> shift & 0xFF) * (Full - percent)) + ((second >> shift & 0xFF) * percent)) / Full;
        return Blend(0) | (Blend(Channel) << Channel) | (Blend(Channel * Half) << (Channel * Half));
    }

    /// <summary>Packs an RGB string into a Win32 color value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The resulting color value.</returns>
    internal static uint Color(string value)
    {
        const int Shift = 16;
        var rgb = uint.Parse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((rgb & 0xFF) << Shift) | (rgb & 0xFF00) | (rgb >> Shift);
    }

    /// <summary>Converts device independent units to native pixels.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The resulting scale value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Scale(int value) => ViewMetrics.Scale(value, _dpi);

    /// <summary>Applies control text and background colors.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="editing">Whether to paint the input control.</param>
    /// <returns>The resulting apply value.</returns>
    internal nint Apply(nint dc, bool editing)
    {
        _ = SetTextColor(dc, Foreground);
        _ = SetBkColor(dc, editing ? Surface : Background);
        return editing ? Field : Brush;
    }

    /// <summary>Paints the selection outline, icon and label of a row.</summary>
    /// <param name="item">The item.</param>
    /// <param name="row">The row.</param>
    /// <param name="selected">The selected.</param>
    /// <param name="applicationIcon">An optional application-owned image copied for this paint.</param>
    internal void Result(in DrawRequest item, in Tile row, bool selected, Windows.ApplicationIcon? applicationIcon = null)
    {
        var dc = item.Context;
        var rect = item.Bounds;
        _ = FillRect(dc, in rect, Brush);
        if (row.Title is null)
        {
            return;
        }

        var inset = Scale(Half);
        var box = Box(rect.Left, rect.Top + inset, rect.Right, rect.Bottom - inset);
        var accent = selected ? Accent : Category(row);
        if (selected)
        {
            HighlightRow(dc, box);
        }

        var left = rect.Left + Scale(Padding);
        var size = Math.Min(Scale(TileSize), rect.Bottom - rect.Top - Scale(Padding));
        var top = (rect.Top + rect.Bottom - size) / Half;
        var icon = Box(left, top, left + size, top + size);
        Round(dc, icon, Surface, Surface, Scale(Padding));
        if (row.Verb == ShellModel.SnapVerb)
        {
            ZoneMap(dc, icon, row.Zone, null, true);
        }
        else if (!DrawApplication(dc, applicationIcon, icon, InlineIcon))
        {
            Text(dc, TileText.Icon(row), icon, Symbols, accent, Center);
        }

        rect.Left = icon.Right + Scale(Gutter);
        var end = DrawResultSync(dc, rect, row.Sync);
        var titleFont = selected ? Strong : Font;
        if (row.Metadata is { } metadata)
        {
            rect.Right = end - Scale(Inset);
            var middle = (rect.Top + rect.Bottom) / Half;
            Text(dc, row.Title, rect with { Bottom = middle }, titleFont, Foreground, SingleLine);
            Text(dc, metadata, rect with { Top = middle }, Small, Muted, SingleLine | PathEllipsis);
            return;
        }

        var badge = WindowsShortcuts.Badge(row);
        const int BadgeCharacter = 8;
        var width = Scale(Math.Max(TagSpace, (badge.Length * BadgeCharacter) + Inset + Gutter));
        rect.Right = end - Math.Min(width, (end - rect.Left) / Half);
        Text(dc, row.Title, rect, titleFont, Foreground, SingleLine);
        var tag = Box(rect.Right, rect.Top, end - Scale(Inset), rect.Bottom);
        if (row.Chart.IsEmpty)
        {
            Text(dc, badge, tag, Small, selected ? Accent : Muted, Right);
        }
        else
        {
            var height = Scale(InlineIcon) / Half;
            var middle = (rect.Top + rect.Bottom) / Half;
            Plot(dc, tag with { Top = middle - height, Bottom = middle + height }, row.Chart.Span);
        }
    }

    /// <summary>Draws an owner-drawn command or task button.</summary>
    /// <param name="item">The item.</param>
    /// <param name="label">The label.</param>
    /// <param name="selected">The selected.</param>
    /// <param name="applicationIcon">The current dock image, or zero for a shell button.</param>
    internal void Button(in DrawRequest item, string label, bool selected, Windows.ApplicationIcon? applicationIcon = null)
    {
        const uint Primary = 106;
        const uint Reveal = 100;
        var dc = item.Context;
        var bounds = item.Bounds;
        var primary = item.Id == Primary;
        var fill = primary ? Surface : Background;
        var accent = primary ? Background : Foreground;
        _ = FillRect(dc, in bounds, primary ? Field : Brush);
        if (primary || selected || item.Id == Reveal)
        {
            var inset = primary ? 0 : Scale(DotSize);
            var rect = Box(inset, inset, bounds.Right - inset, bounds.Bottom - inset);
            Round(dc, rect, primary ? Accent : Tint, selected ? Accent : fill, ControlRadius);
        }

        ButtonLabel(in item, label, WithIcon(dc, applicationIcon, bounds), accent);
    }

    /// <summary>Draws a bounded label and restores the original font.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="label">The label.</param>
    /// <param name="bounds">The bounds.</param>
    /// <param name="font">The font.</param>
    /// <param name="color">The color.</param>
    /// <param name="format">The format.</param>
    private static void Text(nint dc, string label, NativeRect bounds, nint font, uint color, uint format) =>
        _ = DrawLabel(dc, label, bounds, font, color, format);

    /// <summary>Draws a complete label or its visible prefix.</summary>
    /// <param name="dc">Device context.</param>
    /// <param name="label">Original text.</param>
    /// <param name="bounds">Destination rectangle.</param>
    /// <param name="font">Selected font.</param>
    /// <param name="color">Foreground colour.</param>
    /// <param name="format">Native drawing flags.</param>
    /// <param name="length">Optional visible prefix length for file names.</param>
    /// <returns>Height drawn in device pixels, for positioning following text without a second measurement.</returns>
    private static int DrawLabel(nint dc, string label, NativeRect bounds, nint font, uint color, uint format, int? length = null)
    {
        _ = SetTextColor(dc, color);
        _ = SetBkMode(dc, 1);
        var previous = SelectObject(dc, font);
        var height = DrawText(dc, label, length ?? label.Length, ref bounds, format);
        _ = SelectObject(dc, previous);
        return height;
    }

    /// <summary>Paints a rounded surface with reusable stock GDI objects.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="rect">The rect.</param>
    /// <param name="fill">The fill.</param>
    /// <param name="edge">The edge.</param>
    /// <param name="radius">The radius.</param>
    private static void Round(nint dc, NativeRect rect, uint fill, uint edge, int radius)
    {
        const int DcBrush = 18;
        const int DcPen = 19;
        var brush = SelectObject(dc, GetStockObject(DcBrush));
        var pen = SelectObject(dc, GetStockObject(DcPen));
        _ = SetDCBrushColor(dc, fill);
        _ = SetDCPenColor(dc, edge);
        _ = RoundRect(dc, rect.Left, rect.Top, rect.Right, rect.Bottom, radius * Half, radius * Half);
        _ = SelectObject(dc, pen);
        _ = SelectObject(dc, brush);
    }

    /// <summary>Buttons Icon.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The resulting button icon value.</returns>
    private static string? ButtonIcon(uint id) => id switch
    {
        (uint)ShellPage.Windows => "\uE8A9",
        (uint)ShellPage.Controls => "\uE9E9",
        (uint)ShellPage.Settings => "\uE713",
        (uint)ShellPage.Shelf or Desktop.FileWindowButton => "\uE8B7",
        (uint)ShellPage.Plans => "\uE9D5",
        (uint)ShellPage.Notifications => "\uE91C",
        (uint)ShellPage.Pins => "\uE718",
        Desktop.DesktopsButton => TileText.Desktops,
        Desktop.DisplayButton => TileText.Layout,
        _ => null,
    };

    /// <summary>Uses symbols when the compact file strip cannot fit five text labels.</summary>
    /// <param name="id">Native control identifier.</param>
    /// <param name="width">Available device pixels.</param>
    /// <returns>A symbol or null to retain the native caption.</returns>
    private string? FileButtonGlyph(uint id, int width)
    {
        const int LabelWidth = 72;
        return width >= Scale(LabelWidth) ? null : id switch
        {
            Desktop.UpButton => "\uE74A",
            Desktop.ViewButton => "\uE8FD",
            Desktop.FilesButton => "\uE712",
            Desktop.ExplorerButton => "\uE8A7",
            Desktop.InvertButton => "\uE8AB",
            _ => null,
        };
    }

    /// <summary>Buttons Label.</summary>
    /// <param name="item">The item.</param>
    /// <param name="label">The label.</param>
    /// <param name="bounds">The bounds.</param>
    /// <param name="accent">The accent.</param>
    private void ButtonLabel(in DrawRequest item, string label, NativeRect bounds, uint accent)
    {
        const uint Close = 105;
        const uint Disabled = 4;
        var dc = item.Context;
        var glyph = item.Id switch
        {
            Close => TileText.Close,
            Desktop.PinEarlierButton => "\uE74A",
            Desktop.PinLaterButton => "\uE74B",
            Desktop.PreviousPageButton => "\uE76B",
            Desktop.NextPageButton => "\uE76C",
            _ => FileButtonGlyph(item.Id, bounds.Right - bounds.Left),
        };
        if (glyph is not null)
        {
            Text(dc, glyph, bounds, Symbols, (item.State & Disabled) == 0 ? Muted : Line, Center);
            return;
        }

        if (item.Id == (uint)ShellPage.Search)
        {
            bounds.Left += Scale(Inset);
            Wordmark(dc, bounds, TextSize, Strong, accent, $"{BrandLetters}   Search");
            return;
        }

        var icon = ButtonIcon(item.Id);
        if (icon is not null)
        {
            PaintButtonIcon(in item, icon);
            bounds.Left += Scale(InlineIcon + Gutter);
        }

        bounds.Left += Scale(DotSize);
        bounds.Right -= Scale(DotSize);
        Text(dc, label, bounds, Strong, accent, Center);
    }

    /// <summary>Picks the accent for the row category.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The resulting category value.</returns>
    private uint Category(in Tile row) => row.Target switch
    {
        "Plans" or "Calendar" or "Pins" => Gold,
        "Settings" or "Clipboard" or "Notifications" => Iris,
        _ => Accent,
    };

    /// <summary>Paints Button Icon.</summary>
    /// <param name="item">The item.</param>
    /// <param name="icon">The icon.</param>
    private void PaintButtonIcon(in DrawRequest item, string icon)
    {
        var rect = item.Bounds;
        var dc = item.Context;
        rect.Left += Scale(Padding);
        rect.Right = rect.Left + Scale(InlineIcon);
        Text(dc, icon, rect, Symbols, Muted, Center);
    }

    /// <summary>Uses the V symbol as the initial letter while the native controls retain their full captions.</summary>
    /// <param name="dc">Drawing context.</param>
    /// <param name="bounds">Title or button bounds.</param>
    /// <param name="em">Logical font height.</param>
    /// <param name="font">DPI-scaled font.</param>
    /// <param name="color">Letter colour.</param>
    /// <param name="letters">Remaining letters and any action label.</param>
    private void Wordmark(nint dc, NativeRect bounds, int em, nint font, uint color, string letters)
    {
        // Segoe UI's capital baseline sits slightly below the centre of the icon cell.
        const int BaselineDivisor = 12;
        var size = Scale(em);
        var baseline = (size + (BaselineDivisor / Half)) / BaselineDivisor;
        var top = ((bounds.Top + bounds.Bottom - size) / Half) + baseline;
        Brand(dc, bounds.Left, top, size);
        bounds.Left += Scale(em - Half);
        Text(dc, letters, bounds, font, color, SingleLine);
    }

    /// <summary>Draws the embedded application icon at the requested size.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="size">The size.</param>
    private void Brand(nint dc, int x, int y, int size)
    {
        const int Normal = 3;
        _ = DrawIconEx(dc, x, y, Icon, size, size, 0, 0, Normal);
    }

    /// <summary>Symbols Font.</summary>
    /// <param name="size">The size.</param>
    /// <returns>The resulting symbol font value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private nint SymbolFont(int size) =>
        CreateFont(-Scale(size), 0, 0, 0, Regular, 0, 0, 0, 1, 0, 0, ClearType, 0, "Segoe Fluent Icons");

    /// <summary>Creates a DPI-scaled Segoe UI font.</summary>
    /// <param name="size">The size.</param>
    /// <param name="weight">The weight.</param>
    /// <returns>The resulting font for value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private nint FontFor(int size, int weight) =>
        CreateFont(-Scale(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, ClearType, 0, "Segoe UI");

    /// <summary>Reserves space at the trailing edge for a compact sync glyph.</summary>
    /// <param name="dc">Drawing context.</param>
    /// <param name="rect">Row bounds.</param>
    /// <param name="mark">Provider status.</param>
    /// <returns>End of the text area.</returns>
    private int DrawResultSync(nint dc, NativeRect rect, SyncMark mark)
    {
        if (mark == SyncMark.None)
        {
            return rect.Right;
        }

        var status = rect with { Left = rect.Right - Scale(TileSize + Gutter) };
        DrawSync(dc, status, mark);
        return status.Left;
    }
}
