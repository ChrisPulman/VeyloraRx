// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Layout/VeyloraRx.Layout.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AllowUnsafeBlocks=true

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using VeyloraRx.Layout;
using VeyloraRx.Tools.Previews;

// Register only hidden top-level windows created on this thread. Never enumerate the desktop.
const int Batches = 4;

const int Iterations = 256;

const int Warmup = 32;

const int LongEdge = 640;

const int ShortEdge = 360;

const int CardWidth = 220;

const int CardHeight = 120;

const int Failure = 1;

const uint Popup = 0x80000000;

var errors = Console.Error;

var destination = Window(CardWidth, CardHeight);

var landscape = Window(LongEdge, ShortEdge);

var portrait = Window(ShortEdge, LongEdge);

try
{
    using var process = Process.GetCurrentProcess();
    using var preview = new WindowPreview();
    if (destination == 0 || landscape == 0 || portrait == 0 || !Cycle(preview, Warmup))
    {
        errors.WriteLine("A test window or DWM registration was unavailable.");
        return Failure;
    }

    var output = Console.Out;
    output.WriteLine("cycles,elapsed_ms,managed_bytes,private_bytes,handles,gdi_objects,user_objects");
    Report(0, TimeSpan.Zero, 0);
    for (var batch = 1; batch <= Batches; batch++)
    {
        var start = Stopwatch.GetTimestamp();
        var before = GC.GetAllocatedBytesForCurrentThread();
        if (!Cycle(preview, Iterations))
        {
            errors.WriteLine("The compositor rejected an update.");
            return Failure;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Report(batch * Iterations, Stopwatch.GetElapsedTime(start), allocated);
    }

    return 0;

    void Report(int cycles, TimeSpan elapsed, long allocated)
    {
        process.Refresh();
        var gdi = NativeMethods.GetGuiResources(process.Handle, 0);
        var user = NativeMethods.GetGuiResources(process.Handle, 1);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{cycles},{elapsed.TotalMilliseconds:F2},{allocated},{process.PrivateMemorySize64},{process.HandleCount},{gdi},{user}"));
    }
}
finally
{
    Close(portrait);
    Close(landscape);
    Close(destination);
}

bool Cycle(WindowPreview preview, int count)
{
    var full = new DisplayBounds(0, 0, CardWidth, CardHeight);
    var inset = new DisplayBounds(1, 1, CardWidth - 1, CardHeight - 1);
    for (var cycle = 0; cycle < count; cycle++)
    {
        if (!preview.Show(destination, landscape, full)
            || !preview.Show(destination, landscape, full)
            || !preview.Show(destination, landscape, inset)
            || !preview.Show(destination, portrait, full))
        {
            return false;
        }

        preview.Hide();
    }

    return true;
}

static nint Window(int width, int height) =>
    NativeMethods.CreateWindowExW(0, "STATIC", "VeyloraRx preview probe", Popup, 0, 0, width, height, 0, 0, 0, 0);

static void Close(nint window)
{
    if (window != 0)
    {
        _ = NativeMethods.DestroyWindow(window);
    }
}

namespace VeyloraRx.Tools.Previews
{
    /// <summary>Native test window lifetime and per-process GUI counters.</summary>
    internal static partial class NativeMethods
    {
        /// <summary>Creates a test window on the calling thread.</summary>
        /// <param name="extendedStyle">The extended style.</param>
        /// <param name="className">The predefined control class.</param>
        /// <param name="caption">The test caption.</param>
        /// <param name="style">The invisible initial style.</param>
        /// <param name="x">The initial horizontal position.</param>
        /// <param name="y">The initial vertical position.</param>
        /// <param name="width">The initial width.</param>
        /// <param name="height">The initial height.</param>
        /// <param name="parent">The null owner.</param>
        /// <param name="menu">The null menu.</param>
        /// <param name="instance">The predefined-class instance.</param>
        /// <param name="parameter">The null creation parameter.</param>
        /// <returns>The owned private window handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint CreateWindowExW(
            uint extendedStyle, string className, string caption, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

        /// <summary>Releases the specified owned window.</summary>
        /// <param name="window">An owned window handle.</param>
        /// <returns>Nonzero for success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        internal static partial int DestroyWindow(nint window);

        /// <summary>Reads per-process GDI or USER resources.</summary>
        /// <param name="process">Current process handle.</param>
        /// <param name="flags">Resource category.</param>
        /// <returns>The GUI object count.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        internal static partial uint GetGuiResources(nint process, uint flags);
    }
}
