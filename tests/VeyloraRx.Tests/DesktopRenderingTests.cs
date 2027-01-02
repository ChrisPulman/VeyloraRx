// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Validates rendering and file-drop payloads entirely on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Verifies native owner drawing and independently allocated drop handles.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsolatedRenderingAndDrops()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseRendering)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(string.Join('|', trace)).IsEqualTo("1|True|Shelf|1|1|32|False");
    }

    /// <summary>Uses only host-owned windows and test-owned global memory.</summary>
    /// <returns>The observable fixture outcomes.</returns>
    private static List<string> ExerciseRendering()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-rendering-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            var platform = new NoTakeover();
            using var recovery = new RecoverySession(platform);
            using var host = new Desktop(model, recovery);
            host.Prepare(true);
            var trace = new List<string>();
            TraceDrawing(host, trace);
            var bar = FindWindow(HostClass, HostTitle);
            SendDrop(bar, [Path.Combine(root.FullName, "Example.txt")]);
            trace.Add(model.State.Page.ToString());
            trace.Add(model.Shelf.Items.Count.ToString(CultureInfo.InvariantCulture));
            const int BeyondPathCapacity = 4096;
            SendDrop(bar, [new string('x', BeyondPathCapacity)]);
            SendDrop(bar, []);
            trace.Add(model.Shelf.Items.Count.ToString(CultureInfo.InvariantCulture));
            model.Shelf.Clear();
            const int BeyondDropLimit = 33;
            var paths = new string[BeyondDropLimit];
            for (var index = 0; index < paths.Length; index++)
            {
                paths[index] = Path.Combine(root.FullName, $"File-{index}.txt");
            }

            SendDrop(bar, paths);
            trace.Add(model.Shelf.Items.Count.ToString(CultureInfo.InvariantCulture));
            trace.Add(platform.Attempted.ToString());
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Draws each notification shape into a private window's device context.</summary>
    /// <param name="host">The host.</param>
    /// <param name="trace">The drawing result.</param>
    /// <exception cref="Win32Exception">A private device context could not be acquired.</exception>
    private static unsafe void TraceDrawing(Desktop host, List<string> trace)
    {
        const uint DrawItem = 0x2B;
        const uint EraseBackground = 0x14;
        const uint ControlColor = 0x133;
        const int Extent = 100;
        const uint ListBoxType = 2;
        const uint ButtonType = 4;
        _ = Call(host, "apps");
        var panel = GetParent(GetFocus());
        var list = GetDlgItem(panel, ResultsControl);
        var bar = FindWindow(HostClass, HostTitle);
        _ = InvalidateRect(panel, 0, 1);
        _ = UpdateWindow(panel);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        _ = InvalidateRect(dock, 0, 1);
        _ = UpdateWindow(dock);
        var context = NativeMethods.GetDC(bar);
        if (context == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var item = new DrawRequest { Type = ListBoxType, Window = list, Context = context, Bounds = new() { Right = Extent, Bottom = Extent } };
            _ = SendMessage(bar, DrawItem, 0, (nint)(&item));
            item = item with { State = 1, Index = uint.MaxValue };
            _ = SendMessage(bar, DrawItem, 0, (nint)(&item));
            item = item with { Type = ButtonType, Id = 1, Window = GetDlgItem(bar, 1) };
            _ = SendMessage(bar, DrawItem, 0, (nint)(&item));
            const int FirstTaskId = 300;
            item = item with { Id = FirstTaskId, Window = GetDlgItem(dock, FirstTaskId) };
            _ = SendMessage(dock, DrawItem, 0, (nint)(&item));
            _ = SendMessage(panel, DrawItem, 0, (nint)(&item));
            item = item with { Id = FirstTaskId + DisplayStrip.Capacity };
            _ = SendMessage(dock, DrawItem, 0, (nint)(&item));
            item = item with { Id = 0, Window = 0 };
            _ = SendMessage(bar, DrawItem, 0, (nint)(&item));
            _ = SendMessage(bar, ControlColor, (nuint)context, 0);
            _ = SendMessage(bar, ControlColor + 1, (nuint)context, 0);
            trace.Add(SendMessage(bar, EraseBackground, (nuint)context, 0).ToString(CultureInfo.InvariantCulture));
            TracePanelRendering(context, trace);
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(bar, context);
        }
    }

    /// <summary>Exercises all three application image sizes using a borrowed test resource.</summary>
    /// <param name="context">The isolated drawing context.</param>
    /// <param name="colors">The owner of the test image.</param>
    /// <param name="grid">The current panel measurements.</param>
    /// <param name="item">The button bounds.</param>
    private static void PaintApplicationIcons(nint context, Palette colors, in PanelGrid grid, in DrawRequest item)
    {
        const int SharedIcon = 32_512;
        using var image = new Windows.ApplicationIcon(LoadIcon(0, SharedIcon), static _ => true);
        var row = new Tile("Fixture", RoutingLaunchVerb, "application");
        var layout = new ExplorerLayout(grid, colors, false);
        colors.ExplorerRow(item, layout, row, default, image, ExplorerRows.LargeIcons, (true, true));
        colors.ExplorerRow(item, layout, row, default, null, ExplorerRows.SmallIcons, (false, false));
        colors.Result(in item, row, false, image);
        colors.Button(in item, row.Title, true, image);
        colors.Panel(context, in grid, ShellPage.Pins, row, 1, "Display", image);
        var reading = new Tile("CPU", "control", "task-manager") { Chart = "▁▃▄▆█".AsMemory() };
        colors.Panel(context, in grid, ShellPage.Performance, reading, 1, string.Empty);
        colors.Result(new DrawRequest { Context = context, Bounds = grid.Results }, reading, true);
    }

    /// <summary>Exercises page chrome and every preview category at wide, narrow and empty sizes.</summary>
    /// <param name="context">The private drawing context.</param>
    /// <param name="trace">Theme validation outcome.</param>
    private static void TracePanelRendering(nint context, List<string> trace)
    {
        const int Dpi = 96;
        const int WideWidth = 856;
        const int WideHeight = 592;
        const int NarrowWidth = 400;
        const int NarrowHeight = 300;
        using var colors = new Palette("Dark", Dpi);
        var metrics = ViewMetrics.Resolve("Balanced");
        var wide = new PanelGrid(WideWidth, WideHeight, colors, metrics);
        var narrow = new PanelGrid(NarrowWidth, NarrowHeight, colors, metrics);
        var item = new DrawRequest { Context = context, Bounds = new() { Right = NarrowWidth, Bottom = metrics.Row } };
        PaintApplicationIcons(context, colors, in wide, in item);
        foreach (var page in Enum.GetValues<ShellPage>())
        {
            var button = item with { Id = (uint)page };
            colors.Button(in button, page.ToString(), false);
            colors.Button(in button, page.ToString(), true);
            var row = new Tile("Fixture row", "open", page.ToString());
            colors.Result(in item, row, false);
            colors.Result(in item, row, true);
        }

        const string Caption = "Fixture action";
        const uint FirstSurfaceButton = 100;
        for (var id = FirstSurfaceButton; id <= Desktop.InvertButton; id++)
        {
            var button = item with { Id = id };
            colors.Button(in button, Caption, false);
            colors.Button(in button, Caption, true);
            var compact = button with { Bounds = new() { Right = metrics.Row, Bottom = metrics.Row } };
            colors.Button(in compact, Caption, false);
        }

        foreach (var operation in new[] { "Grid", "Columns", "Rows", "Undo" })
        {
            colors.Panel(context, in wide, ShellPage.Layouts, new(operation, ShellModel.ArrangeVerb, operation), 1, "Display");
        }

        colors.Result(in item, default, false);
        _ = colors.Apply(context, true);
        _ = colors.Apply(context, false);
        foreach (var page in Enum.GetValues<ShellPage>())
        {
            colors.Panel(context, in wide, page, default, 0, @"\\.\DISPLAY1");
        }

        foreach (var verb in new[] { "window", "workspace", "launch", "task", "plan", "control", ShellModel.NativeVerb, "reveal", "copy", "theme", "none" })
        {
            colors.Panel(context, in wide, ShellPage.Search, new("Fixture preview", verb, string.Empty), 1, "Fixture display");
        }

        colors.Panel(context, in narrow, ShellPage.Search, default, 0, string.Empty);
        var empty = new PanelGrid(0, 0, colors, metrics);
        colors.Panel(context, in empty, ShellPage.Search, default, 0, string.Empty);
        using var fallback = new Palette(LightTheme, Dpi);
        var fallbackGrid = new PanelGrid(WideWidth, WideHeight, fallback, metrics);
        fallback.Panel(0, in fallbackGrid, ShellPage.Search, default, 0, string.Empty);
        const string HighContrast = "HighContrast";
        const string Midnight = "Midnight";
        using var contrast = new Palette(HighContrast, Dpi);
        using var midnight = new Palette(Midnight, Dpi);
        trace.Add((contrast.Foreground == Palette.Color(ThemePresets.Resolve(HighContrast, false).Foreground)
            && midnight.Background == Palette.Color(ThemePresets.Resolve(Midnight, false).Background)).ToString());
    }

    /// <summary>Transfers one independently allocated DROPFILES payload to the private host.</summary>
    /// <param name="bar">The private host.</param>
    /// <param name="paths">Fixture paths transferred to the private receiver.</param>
    /// <param name="point">Packed client coordinates.</param>
    /// <param name="nonClient">Whether the drop is outside the client area.</param>
    /// <exception cref="Win32Exception">The test-owned payload could not be allocated.</exception>
    private static void SendDrop(nint bar, string[] paths, long point = 0, bool nonClient = false)
    {
        const int HeaderSize = 20;
        const int WideOffset = 16;
        const uint MovableZeroed = 0x42;
        const uint DropFiles = 0x233;
        var bytes = Encoding.Unicode.GetBytes($"{string.Join('\0', paths)}\0\0");
        var memory = NativeMethods.GlobalAlloc(MovableZeroed, (nuint)(HeaderSize + bytes.Length));
        if (memory == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var pointer = NativeMethods.GlobalLock(memory);
        if (pointer == 0)
        {
            _ = NativeMethods.GlobalFree(memory);
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        const int OutsideOffset = 12;
        Marshal.WriteInt32(pointer, HeaderSize);
        Marshal.WriteInt64(pointer, sizeof(int), point);
        Marshal.WriteInt32(pointer, OutsideOffset, nonClient ? 1 : 0);
        Marshal.WriteInt32(pointer, WideOffset, 1);
        Marshal.Copy(bytes, 0, pointer + HeaderSize, bytes.Length);
        _ = NativeMethods.GlobalUnlock(memory);
        _ = SendMessage(bar, DropFiles, (nuint)memory, 0);
    }

    /// <summary>Allocates drawing contexts and independently owned file-drop buffers.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Acquires a private window's drawing context.</summary>
        /// <param name="window">Private window.</param>
        /// <returns>Drawing context.</returns>
        [LibraryImport("user32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GetDC(nint window);

        /// <summary>Releases a private window's drawing context.</summary>
        /// <param name="window">Private window.</param>
        /// <param name="context">Drawing context.</param>
        /// <returns>Native result.</returns>
        [LibraryImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int ReleaseDC(nint window, nint context);

        /// <summary>Allocates a test-owned moveable buffer.</summary>
        /// <param name="flags">Allocation flags.</param>
        /// <param name="size">Byte count.</param>
        /// <returns>Global handle.</returns>
        [LibraryImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalAlloc(uint flags, nuint size);

        /// <summary>Locks a test-owned global buffer.</summary>
        /// <param name="memory">Global handle.</param>
        /// <returns>Writable buffer.</returns>
        [LibraryImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalLock(nint memory);

        /// <summary>Unlocks a test-owned global buffer.</summary>
        /// <param name="memory">Global handle.</param>
        /// <returns>Native result.</returns>
        [LibraryImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int GlobalUnlock(nint memory);

        /// <summary>Releases a failed test allocation before ownership transfer.</summary>
        /// <param name="memory">Global handle.</param>
        /// <returns>Native result.</returns>
        [LibraryImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalFree(nint memory);
    }
}
