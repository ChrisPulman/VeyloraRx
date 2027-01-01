// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Core;
using VeyloraRx.Settings;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Validates themed task docks entirely on a private, unactivated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>First native task control.</summary>
    private const int ThemedTask = 300;

    /// <summary>Width of the deterministic private monitor.</summary>
    private const int ThemedScreenWidth = 1600;

    /// <summary>Number of opposite edges.</summary>
    private const int ThemedTwice = 2;

    /// <summary>Collapsed dock target height.</summary>
    private const int ThemedCollapsedHeight = 3;

    /// <summary>Caption used by direct paint fixtures.</summary>
    private const string ThemedCaption = "Fixture";

    /// <summary>Checks compact placement, active indicators, overflow and auto-hide on each family.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactDesktopDocks()
    {
        var trace = await SessionTrace(CheckThemedDocks);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Exercises each family with a running task, a pin, overflow and no applications.</summary>
    /// <returns>The observable layout and painting outcomes.</returns>
    private static List<string> CheckThemedDocks()
    {
        const int ActiveHandle = 10;
        using var fixture = new RoutingFixture();
        var trace = new List<string>();
        foreach (var theme in new[] { "Windows11Light", "macOS27Light", "Plasma45Light" })
        {
            fixture.Invoke(new(string.Empty, ThemeText, theme));
            fixture.Model.Windows = [new(ActiveHandle, 1, "Active fixture", string.Empty, string.Empty, false, true)];
            _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
            var dock = FindWindow(HostClass, "VeyloraRx Dock");
            _ = GetWindowRect(dock, out var compact);
            var family = ThemePresets.Family(theme);
            var style = DockStyle.For(family);
            var expected = family == ThemeFamily.Mac ? ((DockStyle.Commands + 1) * style.Tile) + (style.Padding * ThemedTwice) : ThemedScreenWidth - (style.Inset * ThemedTwice);
            trace.Add((compact.Right - compact.Left == expected).ToString());
            trace.Add((compact.Left == (ThemedScreenWidth - compact.Right)).ToString());
            var button = GetDlgItem(dock, ThemedTask);
            _ = GetWindowRect(button, out var tile);
            trace.Add((tile.Right - tile.Left == style.Tile && tile.Left > compact.Left && tile.Right < compact.Right).ToString());
            trace.Add(CheckDockPixels(dock, theme).ToString());
            DrawThemedControls(dock, fixture.Host.Panel);
            fixture.Invoke(new(string.Empty, "edge", string.Empty));
            _ = GetWindowRect(dock, out var top);
            trace.Add((top.Top == style.Inset).ToString());
            fixture.Invoke(new(string.Empty, "autohide", string.Empty));
            trace.Add((DockHeight(dock) == ThemedCollapsedHeight).ToString());
            _ = SendMessage(dock, PointerMove, 0, 0);
            _ = SendMessage(dock, CommandMessage, (nuint)ShellPage.Shelf, 0);
            fixture.Invoke(new(string.Empty, "autohide", string.Empty));
            fixture.Invoke(new(string.Empty, "edge", string.Empty));
            SetThemedOverflow(fixture);
            _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
            DrawThemedControls(dock, fixture.Host.Panel);
            fixture.Model.Save(fixture.Model.Settings with { Pins = [] });
            fixture.Model.Windows = [];
            _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        }

        return trace;
    }

    /// <summary>Creates independent task identities beyond the visible dock capacity.</summary>
    /// <param name="fixture">The private host.</param>
    private static void SetThemedOverflow(RoutingFixture fixture)
    {
        fixture.Model.Save(fixture.Model.Settings with { Pins = [Path.Combine(fixture.Root.FullName, "Fixture.exe")] });
        var windows = new WindowItem[DisplayStrip.Capacity + ThemedTwice];
        for (var index = 0; index < windows.Length; index++)
        {
            windows[index] = new(index + 1, 1, "Overflow fixture", string.Empty, string.Empty, false, false);
        }

        fixture.Model.Windows = windows;
    }

    /// <summary>Checks exact running-marker pixels in an independently owned memory bitmap.</summary>
    /// <param name="dock">Private dock used to choose a compatible pixel format.</param>
    /// <param name="theme">Theme under test.</param>
    /// <returns>Whether active and inactive indicator colors match the theme.</returns>
    private static bool CheckDockPixels(nint dock, string theme)
    {
        const int Width = 64;
        const int Height = 80;
        const int Dpi = 96;
        const int SharedIcon = 32_512;
        const int MarkerTop = 4;
        const int MarkerBottom = 5;
        var screen = NativeMethods.GetDC(dock);
        var context = NativeMethods.CreateCompatibleDC(screen);
        var bitmap = NativeMethods.CreateCompatibleBitmap(screen, Width, Height);
        var original = SelectObject(context, bitmap);
        try
        {
            using var colors = new Palette(theme, Dpi);
            using var image = new ApplicationIcon(LoadIcon(0, SharedIcon), static _ => true);
            var item = new DrawRequest { Id = ThemedTask, Context = context, Bounds = new() { Right = Width, Bottom = Height } };
            var y = colors.Family == ThemeFamily.Plasma ? MarkerTop : Height - MarkerBottom;
            colors.DockButton(in item, ThemedCaption, true, true, image);
            var active = NativeMethods.GetPixel(context, Width / ThemedTwice, y);
            colors.DockButton(in item, ThemedCaption, false, true, null);
            var inactive = NativeMethods.GetPixel(context, Width / ThemedTwice, y);
            colors.DockButton(in item, ThemedCaption, false, false, image);
            return active == colors.Accent && inactive == colors.Muted;
        }
        finally
        {
            _ = SelectObject(context, original);
            _ = DeleteObject(bitmap);
            _ = NativeMethods.DeleteDC(context);
            _ = NativeMethods.ReleaseDC(dock, screen);
        }
    }

    /// <summary>Routes real owner-draw requests through the themed footer and a panel fallback.</summary>
    /// <param name="dock">Private footer.</param>
    /// <param name="panel">Private launcher panel.</param>
    private static unsafe void DrawThemedControls(nint dock, nint panel)
    {
        const uint Draw = 0x2B;
        const uint OutsideTask = 399;
        const int Width = 58;
        const int Height = 54;
        var context = NativeMethods.GetDC(dock);
        try
        {
            ReadOnlySpan<uint> commands =
                [(uint)ShellPage.Calendar, (uint)ShellPage.Search, (uint)ShellPage.Controls, (uint)ShellPage.Windows,
                 (uint)Desktop.DesktopsButton, (uint)ShellPage.Pins, (uint)ShellPage.Shelf, ThemedTask, OutsideTask];
            foreach (var id in commands)
            {
                var item = new DrawRequest { Id = id, Window = GetDlgItem(dock, (int)id), Context = context, Bounds = new() { Right = Width, Bottom = Height } };
                _ = SendMessage(dock, Draw, 0, (nint)(&item));
                item = item with { State = 0x11 };
                _ = SendMessage(dock, Draw, 0, (nint)(&item));
                _ = SendMessage(panel, Draw, 0, (nint)(&item));
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(dock, context);
        }
    }

    /// <summary>Owns test-only bitmap drawing resources.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Creates an independent device context.</summary>
        /// <param name="context">Compatible source.</param>
        /// <returns>Owned context.</returns>
        [LibraryImport("gdi32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint CreateCompatibleDC(nint context);

        /// <summary>Creates a test bitmap.</summary>
        /// <param name="context">Compatible source.</param>
        /// <param name="width">Pixel width.</param>
        /// <param name="height">Pixel height.</param>
        /// <returns>Owned bitmap.</returns>
        [LibraryImport("gdi32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint CreateCompatibleBitmap(nint context, int width, int height);

        /// <summary>Reads an indicator pixel.</summary>
        /// <param name="context">Owned drawing context.</param>
        /// <param name="x">Pixel column.</param>
        /// <param name="y">Pixel row.</param>
        /// <returns>Native color.</returns>
        [LibraryImport("gdi32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial uint GetPixel(nint context, int x, int y);

        /// <summary>Releases a test drawing context.</summary>
        /// <param name="context">Owned context.</param>
        /// <returns>Native result.</returns>
        [LibraryImport("gdi32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int DeleteDC(nint context);
    }
}
