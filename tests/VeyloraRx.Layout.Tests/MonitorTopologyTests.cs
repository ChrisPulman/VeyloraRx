// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;

namespace VeyloraRx.Layout.Tests;

/// <summary>Tests read-only native topology and deterministic fallback paths.</summary>
[System.Diagnostics.DebuggerDisplay("Monitor topology tests")]
public sealed class MonitorTopologyTests
{
    /// <summary>Verifies native signed coordinates for displays above and left of primary.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task PreservesNegativeCoordinates()
    {
        const int Left = -1920;
        const int Top = -1080;
        DisplayBounds rectangle;
        unsafe
        {
            var coordinates = stackalloc int[] { Left, Top, 0, 0 };
            rectangle = MonitorTopology.ReadRectangle((byte*)coordinates);
        }

        await Assert.That(rectangle).IsEqualTo(new(Left, Top, 0, 0));
    }

    /// <summary>Verifies live monitor metadata using read-only native calls.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ReadsCurrentTopology()
    {
        var monitors = MonitorTopology.Enumerate();
        await Assert.That(monitors.Length).IsGreaterThan(0);
        foreach (var monitor in monitors)
        {
            await Assert.That(monitor.Handle).IsNotEqualTo(0);
            await Assert.That(monitor.Name.Length).IsGreaterThan(0);
            await Assert.That(monitor.Bounds.Right).IsGreaterThan(monitor.Bounds.Left);
            await Assert.That(monitor.Bounds.Bottom).IsGreaterThan(monitor.Bounds.Top);
            await Assert.That(monitor.Dpi).IsGreaterThan(0);
        }

        await Assert.That(Array.Exists(monitors, static item => item.Primary)).IsTrue();
        await Assert.That(MonitorTopology.ForWindow(0)).IsNotEqualTo(0);
        await Assert.That(MonitorTopology.ForPointer()).IsNotEqualTo(0);
        await Assert.That(MonitorTopology.ForPointer(static _ => 0)).IsEqualTo(MonitorTopology.ForWindow(0));
        await Assert.That(MonitorTopology.ReadSystemDpi()).IsGreaterThan(0);
        await Assert.That(MonitorTopology.ReadDpi(0)).IsEqualTo(0);
        await Assert.That(static () => MonitorTopology.ReadMonitor(0)).Throws<Win32Exception>();
    }

    /// <summary>Checks that callbacks cannot unwind exceptions through native frames.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task PropagatesEnumerationFailures()
    {
        await Assert.That(static () => MonitorTopology.EnumerateHandles(static _ => throw new InvalidOperationException("Visitor failure."))).Throws<InvalidOperationException>();
        await Assert.That(static () => MonitorTopology.EnumerateHandles(static _ => { }, static (_, _) => 0)).Throws<Win32Exception>();
    }

    /// <summary>Checks the full per-monitor, system, standard DPI fallback chain.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DpiFallbacks()
    {
        const int StandardDpi = 96;
        const int MonitorDpi = 144;
        const int SystemDpi = 120;
        await Assert.That(MonitorTopology.ResolveDpi(static () => MonitorDpi, static () => SystemDpi)).IsEqualTo(MonitorDpi);
        await Assert.That(MonitorTopology.ResolveDpi(static () => 0, static () => SystemDpi)).IsEqualTo(SystemDpi);
        await Assert.That(MonitorTopology.ResolveDpi(static () => 0, static () => 0)).IsEqualTo(StandardDpi);
        await Assert.That(MonitorTopology.ResolveDpi(static () => throw new DllNotFoundException(), static () => SystemDpi)).IsEqualTo(SystemDpi);
        await Assert.That(MonitorTopology.ResolveDpi(static () => throw new EntryPointNotFoundException(), static () => 0)).IsEqualTo(StandardDpi);
    }
}
