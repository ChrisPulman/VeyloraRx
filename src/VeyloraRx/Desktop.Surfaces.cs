// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using VeyloraRx.Core;
using VeyloraRx.Layout;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

    /// <summary>Owns native control layout and painting.</summary>
internal sealed partial class Desktop
{
    /// <summary>Defines the input length.</summary>
    internal const int InputLength = 1024;

    /// <summary>Defines the reveal button.</summary>
    private const int RevealButton = 100;

    /// <summary>Defines the resume button.</summary>
    private const int ResumeButton = 101;

    /// <summary>Defines the quit button.</summary>
    private const int QuitButton = 102;

    /// <summary>Defines the status button.</summary>
    private const int StatusButton = 103;

    /// <summary>Defines the edit id.</summary>
    private const int EditId = 200;

    /// <summary>Defines the list id.</summary>
    private const int ListId = 201;

    /// <summary>Defines the first task.</summary>
    private const int FirstTask = 300;

    /// <summary>Defines the gap.</summary>
    private const int Gap = 12;

    /// <summary>Defines the margin.</summary>
    private const int Margin = 16;

    /// <summary>Defines the two.</summary>
    private const int Two = 2;

    /// <summary>Defines the set font.</summary>
    private const uint SetFont = 0x30;

    /// <summary>Defines the no activate.</summary>
    private const uint NoActivate = 0x10;

    /// <summary>Defines the item height.</summary>
    private const uint ItemHeight = 0x1A0;

    /// <summary>Defines the select list item.</summary>
    private const uint SelectListItem = 0x186;

    /// <summary>Defines the reset list.</summary>
    private const uint ResetList = 0x184;

    /// <summary>Defines the add string.</summary>
    private const uint AddString = 0x180;

    /// <summary>Defines the child button.</summary>
    private const uint ChildButton = 0x5001000B;

    /// <summary>Tracks the captions.</summary>
    private readonly Dictionary<nint, string> _captions = [];

    /// <summary>Status text shared by all monitor headers.</summary>
    private readonly StatusCaption _status = new();

    /// <summary>Shared layout for the sidebar, header, list, search and footer.</summary>
    private PanelGrid _grid;

    /// <summary>Human-readable label updated with the active monitor.</summary>
    private string _displayLabel = string.Empty;

    /// <summary>Writes a native frame attribute.</summary>
    /// <param name="window">Owned window.</param>
    /// <param name="attribute">DWM attribute.</param>
    /// <param name="value">Attribute value.</param>
    /// <param name="size">Size in bytes.</param>
    /// <returns>Native status code.</returns>
    internal delegate int FrameWriter(nint window, uint attribute, in uint value, uint size);

    /// <summary>Gets the compositor boundary for native frame styling.</summary>
    internal FrameWriter SetFrameAttribute { get; init; } = DwmSetWindowAttribute;

    /// <summary>Creates a popup and installs the message callback.</summary>
    /// <param name="title">The title.</param>
    /// <param name="strip">The strip.</param>
    /// <param name="parent">The parent.</param>
    /// <returns>Whether the operation succeeded.</returns>
    /// <exception cref="Win32Exception">Windows refused to create the requested window.</exception>
    internal nint Surface(string title, bool strip, nint parent)
    {
        const uint StripStyle = 0x82000000;
        const uint WindowStyle = 0x82080000;
        const uint StripFlags = 0x08000088;
        const uint PanelFlags = 0x00000088;
        var window = CreateWindowEx(strip ? StripFlags : PanelFlags, "Static", title, strip ? StripStyle : WindowStyle, 0, 0, 0, 0, parent, 0, 0, 0);
        return AttachWindow(window);
    }

    /// <summary>Creates a child control and records its accessible caption.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="id">The id.</param>
    /// <param name="label">The label.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="style">The style.</param>
    /// <param name="bounds">Initial placement in the parent client area.</param>
    /// <returns>The resulting child value.</returns>
    /// <exception cref="Win32Exception">Windows refused to create the requested window.</exception>
    internal nint Child(nint parent, int id, string label, string kind = "Button", uint style = ChildButton, NativeRect bounds = default)
    {
        var handle = CreateWindowEx(0, kind, label, style, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, parent, id, 0, 0);
        if (handle == 0)
        {
            throw new Win32Exception();
        }

        _captions[handle] = label;
        return handle;
    }

    /// <summary>Moves a child without activating the parent.</summary>
    /// <param name="handle">The handle.</param>
    /// <param name="left">The left.</param>
    /// <param name="top">The top.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private static void Place(nint handle, int left, int top, int width, int height) =>
        _ = SetWindowPos(handle, 0, left, top, width, height, NoActivate);

    /// <summary>Moves Control.</summary>
    /// <param name="handle">The handle.</param>
    /// <param name="bounds">The bounds.</param>
    private static void MoveControl(nint handle, NativeRect bounds)
    {
        Place(handle, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        _ = ShowWindow(handle, bounds.Right > bounds.Left ? ShowWithoutActivation : Hide);
    }

    /// <summary>Arranges Bar.</summary>
    /// <param name="strip">The strip.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private static void ArrangeBar(DisplayStrip strip, int width, int height)
    {
        const int MinimumIslandWidth = 1240;
        if (strip.Colors.Family == Settings.ThemeFamily.VeyloraRx && width >= strip.Colors.Scale(MinimumIslandWidth))
        {
            ArrangeGroups(strip, width, height);
            return;
        }

        RoundSurface(strip.Header, width, height, 0);
        const int LaunchWidth = 174;
        const int RevealWidth = 230;
        const int SmallWidth = 112;
        const int StatusWidth = 332;
        var bar = strip.Header;
        var scale = strip.Colors;
        var edge = Math.Max(0, width - scale.Scale(RevealWidth));
        Place(GetDlgItem(bar, RevealButton), edge, 0, width - edge, height);
        var left = Math.Min(scale.Scale(LaunchWidth), edge);
        Place(GetDlgItem(bar, (int)ShellPage.Search), 0, 0, left, height);
        ReadOnlySpan<ShellPage> pages = [ShellPage.Plans, ShellPage.Controls, ShellPage.Notifications, ShellPage.Settings];
        foreach (var page in pages)
        {
            var next = Math.Min(scale.Scale(SmallWidth), edge - left);
            Place(GetDlgItem(bar, (int)page), left, 0, next, height);
            left += next;
        }

        var size = Math.Min(scale.Scale(StatusWidth), edge - left);
        Place(GetDlgItem(bar, StatusButton), edge - size, 0, size, height);
    }

    /// <summary>Installs the dispatcher on a newly created native surface.</summary>
    /// <param name="window">Unowned HWND.</param>
    /// <returns>The successfully subclassed window.</returns>
    private unsafe nint AttachWindow(nint window)
    {
        var previous = SetWindowLongPtr(window, Procedure, (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&Dispatch);
        if (previous == 0)
        {
            var error = new Win32Exception();
            _ = DestroyWindow(window);
            throw error;
        }

        _previous = previous;
        return window;
    }

    /// <summary>Scales a logical distance at the current DPI.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The resulting px value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Px(int value) => _palette.Scale(value);

    /// <summary>Creates Surfaces.</summary>
    private void CreateSurfaces()
    {
        const uint InputStyle = 0x50010080;
        const uint ListStyle = 0x50010151;
        const uint LimitText = 0xC5;
        ReconcileDisplays();
        _palette = new(_model.Settings.Theme, _active.Dpi) { LeftAligned = _model.Settings.WindowsLeftAligned, WindowsSearch = _model.Settings.WindowsSearch };
        _panelOwner = new(Surface("VeyloraRx", false, Bar));
        _resumeOwner = new(Surface("Windows controls", false, 0));
        Edit = Child(Panel, EditId, string.Empty, "Edit", InputStyle);
        ListWindow = Child(Panel, ListId, string.Empty, "ListBox", ListStyle);
        _ = SendMessage(Edit, LimitText, InputLength, 0);
        _ = Child(ResumeWindow, ResumeButton, "Resume VeyloraRx");
        _ = Child(ResumeWindow, QuitButton, "Quit");
        _ = Child(Panel, CloseButton, "Close");
        _ = Child(Panel, CloseViewButton, "Close view");
        _ = Child(Panel, ActionButton, "Open");
        _ = Child(Panel, FileWindowButton, "File Explorer");
        _ = Child(Panel, DesktopsButton, "Task View");
        _ = Child(Panel, DisplayButton, "Layout");
        _ = Child(Panel, PreviousPageButton, "Previous results");
        _ = Child(Panel, NextPageButton, "Next results");
    }

    /// <summary>Creates Strip.</summary>
    /// <param name="monitor">The monitor.</param>
    private void CreateStrip(in DisplayMonitor monitor)
    {
        var header = new OwnedWindow(Surface(_strips.Count == 0 ? "VeyloraRx Desktop" : "VeyloraRx Bar", true, Bar));
        var footer = new OwnedWindow(Surface("VeyloraRx Dock", true, header.Window));
        var strip = new DisplayStrip(header, footer, monitor, _model.Settings.Theme);
        _strips.Add(strip);
        var bar = strip.Header;
        var dock = strip.Footer;
        DragAcceptFiles(dock, 1);
        _ = Child(bar, (int)ShellPage.Search, "VeyloraRx   Search");
        _ = Child(bar, (int)ShellPage.Plans, "Plans");
        _ = Child(bar, (int)ShellPage.Controls, "Controls");
        _ = Child(bar, (int)ShellPage.Notifications, "Alerts");
        _ = Child(bar, (int)ShellPage.Settings, "Settings");
        _ = Child(bar, RevealButton, "Show Windows controls");
        _ = Child(bar, StatusButton, nameof(ShellPage.Calendar));
        _ = Child(dock, (int)ShellPage.Search, "Search");
        _ = Child(dock, (int)ShellPage.Controls, "Quick settings");
        _ = Child(dock, (int)ShellPage.Calendar, nameof(ShellPage.Calendar));
        _ = Child(dock, (int)ShellPage.Windows, "Windows");
        _ = Child(dock, DesktopsButton, "Task View");
        _ = Child(dock, (int)ShellPage.Pins, "Pins");
        _ = Child(dock, (int)ShellPage.Shelf, "Shelf");
        for (var index = 0; index < strip.Buttons.Length; index++)
        {
            strip.Buttons[index] = Child(dock, FirstTask + index, string.Empty);
            _ = ShowWindow(strip.Buttons[index], Hide);
        }
    }

    /// <summary>Invalidates the control only if its caption changed.</summary>
    /// <param name="child">The child.</param>
    /// <param name="label">The label.</param>
    private void Caption(nint child, string label)
    {
        if (_captions[child] == label)
        {
            return;
        }

        _captions[child] = label;
        _ = SetWindowText(child, label);
        _ = InvalidateRect(child, 0, 0);
    }

    /// <summary>Recomputes every display strip and the shared popup.</summary>
    private void Arrange()
    {
        foreach (var strip in _strips)
        {
            ArrangeStrip(strip);
        }

        ArrangePopups();
        UpdateDock();
        RefreshStatus();
    }

    /// <summary>Arranges Popups.</summary>
    private void ArrangePopups()
    {
        const int ResumeWidth = 264;
        const int ResumeHeight = 68;
        const int ResumeSpan = 156;
        const int QuitWidth = 76;
        const int ControlHeight = 44;
        SetFrame(Panel);
        SetFrame(ResumeWindow);
        var area = _active.WorkArea;
        _ = SetWindowPos(ResumeWindow, SurfaceTop, area.Right - Px(ResumeWidth + Gap), area.Top + Px(Gap), Px(ResumeWidth), Px(ResumeHeight), NoActivate);
        Place(GetDlgItem(ResumeWindow, ResumeButton), Px(Gap), Px(Gap), Px(ResumeSpan), Px(ControlHeight));
        Place(GetDlgItem(ResumeWindow, QuitButton), Px(ResumeSpan + Margin), Px(Gap), Px(QuitWidth), Px(ControlHeight));
        ArrangePanel(area);
    }

    /// <summary>Tints the native title bar with the current palette.</summary>
    /// <param name="window">Shell popup.</param>
    private void SetFrame(nint window)
    {
        const uint CornerPreference = 33;
        const uint Rounded = 2;
        const uint BorderColor = 34;
        const uint TitleColor = 35;
        const uint TextColor = 36;
        const uint SetIcon = 0x0080;
        _ = SetFrameAttribute(window, CornerPreference, Rounded, sizeof(uint));
        _ = SetFrameAttribute(window, BorderColor, _palette.Line, sizeof(uint));
        _ = SetFrameAttribute(window, TitleColor, _palette.Background, sizeof(uint));
        _ = SetFrameAttribute(window, TextColor, _palette.Foreground, sizeof(uint));
        _ = SendMessage(window, SetIcon, 0, _palette.Icon);
    }

    /// <summary>Arranges Panel.</summary>
    /// <param name="display">The display.</param>
    private void ArrangePanel(DisplayBounds display)
    {
        _displayLabel = _active.Name.Replace(@"\\.\DISPLAY", "Display ", StringComparison.OrdinalIgnoreCase);
        var bounds = Metrics.Popup(display, _active.Dpi);
        _ = SetWindowPos(Panel, SurfaceTop, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, NoActivate);
        _ = GetClientRect(Panel, out var client);
        _grid = new(client.Right, client.Bottom, _palette, Metrics);
        RoundSurface(Panel, client.Right, client.Bottom, _palette.OuterRadius);
        MoveControl(Edit, _grid.Input);
        MoveControl(ListWindow, _grid.Results);
        MoveControl(GetDlgItem(Panel, DesktopsButton), _grid.Desktops);
        MoveControl(GetDlgItem(Panel, DisplayButton), _grid.Layout);
        MoveControl(GetDlgItem(Panel, FileWindowButton), _grid.Explorer);
        MoveControl(GetDlgItem(Panel, CloseButton), _grid.Close);
        ArrangeViewClose();
        MoveControl(GetDlgItem(Panel, ActionButton), _grid.Action);
        _ = SendMessage(Edit, SetFont, (nuint)_palette.SearchFont, 1);
        _ = SendMessage(ListWindow, SetFont, (nuint)_palette.Font, 1);
        _ = SendMessage(ListWindow, ItemHeight, 0, Px(Metrics.Row));
        ArrangeGallery();
        ArrangePaging();
        UpdatePreview();
        _ = InvalidateRect(Panel, 0, 0);
    }

    /// <summary>Arranges Dock.</summary>
    /// <param name="strip">The strip.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private void ArrangeDock(DisplayStrip strip, int width, int height)
    {
        if (strip.Colors.Family != Settings.ThemeFamily.VeyloraRx)
        {
            SizeDock(strip, strip.Collapsed);
            return;
        }

        ArrangePanelTools(strip.Footer, 0, 0, 0, 0, default);
        const int GroupWidth = 116;
        const int GroupCount = 4;
        var start = Math.Min(strip.Colors.Scale(GroupWidth), width / GroupCount);
        var aside = start * Two;
        var dock = strip.Footer;
        var offset = strip.Collapsed ? height : 0;
        Place(GetDlgItem(dock, (int)ShellPage.Windows), 0, offset, start, height);
        Place(GetDlgItem(dock, DesktopsButton), start, offset, start, height);
        Place(GetDlgItem(dock, (int)ShellPage.Pins), width - aside, offset, start, height);
        Place(GetDlgItem(dock, (int)ShellPage.Shelf), width - start, offset, start, height);
        var area = width - (aside * Two);
        strip.Slots = Math.Min(area / strip.Colors.Scale(Metrics.Slot), strip.Buttons.Length);
        for (var i = 0; i < strip.Slots; i++)
        {
            var x = aside + (area * i / strip.Slots);
            Place(strip.Buttons[i], x, offset, aside + (area * (i + 1) / strip.Slots) - x, height);
        }
    }

    /// <summary>Samples system activity and updates the clock.</summary>
    private void RefreshStatus()
    {
        if (!HasVisibleStatus())
        {
            return;
        }

        try
        {
            var sample = ReadMetrics();
            _model.Samples.Add(sample);
            DateTimeOffset? local = _model.Settings.ShowClock ? TimeProvider.System.GetLocalNow() : null;
            UpdateStatus(_status.Format(sample.CpuPercent, sample.MemoryPercent, local));
        }
        catch (Win32Exception)
        {
            UpdateStatus(nameof(ShellPage.Calendar));
        }
    }

    /// <summary>Publishes one shared label across attached monitors.</summary>
    /// <param name="text">The text.</param>
    private void UpdateStatus(string text)
    {
        foreach (var strip in _strips)
        {
            Caption(GetDlgItem(strip.Header, StatusButton), text);
            Caption(GetDlgItem(strip.Footer, (int)ShellPage.Calendar), _status.Clock);
        }
    }

    /// <summary>Paints Surface.</summary>
    /// <param name="window">The window.</param>
    private unsafe void PaintSurface(nint window)
    {
        const int PaintStructCapacity = 96;
        byte* buffer = stackalloc byte[PaintStructCapacity];
        var context = BeginPaint(window, buffer);
        try
        {
            if (window == Panel)
            {
                if (_gallery)
                {
                    _palette.Gallery(context, _grid, State.SelectedIndex);
                    return;
                }

                var selected = PreviewRow;
                _palette.Panel(context, _grid, State.Page, selected, ResultCount, _displayLabel, RowIcon(selected, PreviewPixels, State.SelectedIndex));
                return;
            }

            _ = GetClientRect(window, out var bounds);
            var colors = StripFor(window)?.Colors ?? _palette;
            _ = FillRect(context, in bounds, colors.Brush);
        }
        finally
        {
            _ = EndPaint(window, buffer);
        }
    }

    /// <summary>Paints Item.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="item">The item.</param>
    private void PaintItem(nint parent, in DrawRequest item)
    {
        const uint Highlight = 0x11;
        var selected = (item.State & Highlight) != 0;
        if (item.Window == ListWindow)
        {
            var row = item.Index < ResultCount ? ResultAt((int)item.Index) : default;
            _palette.Result(in item, row, selected, RowIcon(row, SmallPixels, (int)item.Index));
            return;
        }

        PaintCommand(parent, in item, selected);
    }

    /// <summary>Suppresses polling while all status surfaces have yielded to Windows.</summary>
    /// <returns>Whether a display or the open performance panel needs a reading.</returns>
    private bool HasVisibleStatus()
    {
        if (_revealed)
        {
            return false;
        }

        foreach (var strip in _strips)
        {
            if (!strip.Fullscreen)
            {
                return true;
            }
        }

        return State.Page == ShellPage.Performance;
    }
}
