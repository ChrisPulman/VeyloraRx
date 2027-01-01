// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises native gallery input, drawing and monitor changes on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>The entry point for viewing every preset.</summary>
    private const string GalleryQuery = "#";

    /// <summary>Identifier of the first gallery button.</summary>
    private const int GalleryStart = 210;

    /// <summary>Verifies that settings, search, pointer and keyboard input agree on the same theme.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task ChangesAppearanceOnPrivateDesktop()
    {
        var trace = await SessionTrace(ExerciseGallery);
        await Assert.That(trace).IsEqualTo("True|True|macOS27Light|Plasma45Dark|Plasma45Dark|True|True|True");
    }

    /// <summary>Verifies both day and night painting at two densities for all choices.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RendersThemeGallery()
    {
        var trace = await SessionTrace(RenderStyles);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Exercises a reserved floating dock and a narrow display using a simulated Explorer.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ThemedReservationRetainsCompactDock()
    {
        var trace = await SessionTrace(ReserveThemedDock);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Chooses a style and filters the list.</summary>
    /// <returns>State transitions.</returns>
    private static List<string> ExerciseGallery()
    {
        using var fixture = new RoutingFixture();
        var host = fixture.Host;
        var model = fixture.Model;
        const uint KeyDown = 0x100;
        const int PlasmaDarkIndex = 8;
        _ = Call(host, "settings");
        fixture.Invoke(model.Rows.Find(static row => row.Target == GalleryQuery));
        var button = GetDlgItem(host.Panel, GalleryStart);
        var trace = new List<string> { (IsWindowVisible(button) != 0).ToString() };
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in model.Rows)
        {
            _ = names.Add(row.Target);
        }

        trace.Add(names.SetEquals(ThemePresets.Names).ToString());
        _ = UpdateWindow(host.Panel);
        _ = UpdateWindow(button);
        foreach (var key in new nuint[] { 0x25, 0x27, 0x26, 0x28, 0x27, 0x28, 0x0D })
        {
            _ = host.RouteKey(new() { Window = GetFocus(), Message = KeyDown, Word = key }, out _);
        }

        trace.Add(model.Settings.Theme);
        _ = SendMessage(host.Panel, CommandMessage, GalleryStart + PlasmaDarkIndex, 0);
        trace.Add(model.Settings.Theme);
        _ = Call(host, WorkerSearch, "#Plasma45Dark");
        _ = SendMessage(host.Panel, CommandMessage, GalleryStart, 0);
        trace.Add(model.Rows[0].Target);
        trace.Add((IsWindowVisible(button) == 0).ToString());
        model.Reload();
        trace.Add((model.Settings.Theme == "Plasma45Dark").ToString());
        _ = Call(host, WorkerSearch, "#Windows 11");
        trace.Add((model.Rows.Count == Appearance.Columns).ToString());
        return trace;
    }

    /// <summary>Draws all choices using a real device context.</summary>
    /// <returns>Layout and error checks.</returns>
    private static List<string> RenderStyles()
    {
        using var fixture = new RoutingFixture();
        var dc = NativeMethods.GetDC(fixture.Host.Panel);
        var valid = true;
        try
        {
            foreach (var dark in new[] { true, false })
            {
                valid &= DrawStyles(dc, dark);
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(fixture.Host.Panel, dc);
        }

        const int Radius = 4;
        const int Size = 20;
        Desktop.RoundSurface(0, Size, Size, Radius);
        Desktop.RoundSurface(0, Size, Size, 0);
        nint Region() => CreateRoundRectRgn(0, 0, Size, Size, Radius, Radius);
        var trace = new List<string> { valid.ToString() };
        trace.Add((Desktop.JoinGroups(Region(), 0, Region()) == 0).ToString());
        trace.Add((Desktop.JoinGroups(Region(), Region(), 0) == 0).ToString());
        var combined = Desktop.JoinGroups(Region(), Region(), Region());
        trace.Add((DeleteObject(combined) != 0).ToString());
        return trace;
    }

    /// <summary>Checks theme-specific shapes and non-overlap of the gallery buttons.</summary>
    /// <param name="dc">Native target.</param>
    /// <param name="dark">OS preference.</param>
    /// <returns>Whether all buttons fit.</returns>
    private static bool DrawStyles(nint dc, bool dark)
    {
        const int Normal = 96;
        const int Larger = 144;
        const uint Focus = 0x10;
        var metrics = ViewMetrics.Resolve("Compact");
        var valid = true;
        foreach (var name in ThemePresets.Names)
        {
            using var colors = new Palette(name, dark ? Larger : Normal, dark) { LeftAligned = dark };
            var grid = new PanelGrid(colors.Scale(metrics.Width), colors.Scale(metrics.Height), colors, metrics);
            var row = new Tile("Settings", "open", "Settings");
            colors.Panel(dc, grid, ShellPage.Settings, row, 1, "Display");

            colors.Result(new() { Context = dc, Bounds = grid.StyleButton(0, colors) }, row, true);
            var index = 0;
            foreach (var theme in Appearance.Choices)
            {
                colors.Gallery(dc, grid, index);
                var box = grid.StyleButton(index, colors);
                valid &= box.Left >= grid.Search.Left && box.Right <= grid.Search.Right && box.Top >= grid.Results.Top && box.Bottom <= grid.Detail.Bottom;
                var bounds = new NativeRect { Right = box.Right - box.Left, Bottom = box.Bottom - box.Top };
                var item = new DrawRequest { Context = dc, Bounds = bounds, State = dark ? Focus : 0 };
                colors.StyleButton(item, theme, name == theme.Choice.Target, index == 0);
                index++;
            }
        }

        return valid;
    }

    /// <summary>Checks work-area negotiation and the list fallback on narrow screens.</summary>
    /// <returns>Observed reservation and control states.</returns>
    private static List<string> ReserveThemedDock()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        var screen = FixtureScreens().Primary;
        model.Save(model.Settings with { Theme = "macOS27Dark", DockReserve = true, Takeover = true });
        using var host = new Desktop(model, recovery, layout: probe) { EnumerateDisplays = () => [screen] };
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        _ = Call(host, "resume");
        var trace = new List<string> { probe.Hidden.ToString() };
        _ = GetWindowRect(FindWindow(HostClass, "VeyloraRx Dock"), out var dock);
        trace.Add((dock.Right - dock.Left < screen.Bounds.Right).ToString());
        const int Width = 540;
        screen = screen with { Bounds = screen.Bounds with { Right = Width }, WorkArea = screen.WorkArea with { Right = Width } };
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        _ = Call(host, WorkerSearch, GalleryQuery);
        trace.Add((IsWindowVisible(GetDlgItem(host.Panel, ResultsControl)) != 0).ToString());
        trace.Add((GetDlgItem(host.Panel, GalleryStart) == 0).ToString());
        return trace;
    }
}
