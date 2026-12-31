// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Simulates layout-specific monitor and placement calls.</summary>
[System.Diagnostics.DebuggerDisplay("Fake layout calls")]
internal sealed class FakeLayoutApi : ILayoutNativeApi
{
    /// <summary>Defines an external task process.</summary>
    private const uint ExternalProcess = 2;

    /// <summary>Defines the native placement size.</summary>
    private const uint PlacementSize = 44;

    /// <summary>Defines an original maximized display state.</summary>
    private const uint Maximized = 3;

    /// <summary>Gets or sets monitor information.</summary>
    internal NativeMethods.MonitorInfo Information { get; set; } = new() { Monitor = new() { Left = -1, Top = -1, Right = 1, Bottom = 1 }, Work = new() { Left = 0, Top = 0, Right = 1, Bottom = 1 } };

    /// <summary>Gets or sets original placement.</summary>
    internal NativeMethods.WindowPlacement Placement { get; set; } = new()
    {
        Length = PlacementSize,
        Flags = ExternalProcess,
        ShowCommand = Maximized,
        MinimumPosition = new() { X = -1, Y = -1 },
        MaximumPosition = new() { X = 1, Y = 1 },
        NormalPosition = new() { Left = 0, Top = 0, Right = 1, Bottom = 1 },
    };

    /// <summary>Gets or sets anchor validity.</summary>
    internal bool ValidAnchor { get; set; } = true;

    /// <summary>Gets or sets monitor availability.</summary>
    internal bool MonitorAvailable { get; set; } = true;

    /// <summary>Gets or sets the selected monitor handle.</summary>
    internal long MonitorHandle { get; set; } = 1;

    /// <summary>Gets or sets placement availability.</summary>
    internal bool PlacementAvailable { get; set; } = true;

    /// <summary>Gets or sets placement acceptance.</summary>
    internal bool Accepted { get; set; } = true;

    /// <summary>Gets or sets the current process identity.</summary>
    internal uint ProcessId { get; set; } = ExternalProcess;

    /// <summary>Gets or sets live minimization.</summary>
    internal bool Minimized { get; set; }

    /// <summary>Gets or sets the tool-window coordinate exception.</summary>
    internal bool ScreenCoordinates { get; set; }

    /// <summary>Gets or sets a task assigned to another monitor.</summary>
    internal long OtherMonitorWindow { get; set; }

    /// <summary>Gets the latest monitor-selection handle.</summary>
    internal long SelectedWindow { get; private set; }

    /// <summary>Gets the anchor used for the captured monitor.</summary>
    internal long CapturedAnchor { get; private set; }

    /// <summary>Gets the latest applied placement.</summary>
    internal NativeMethods.WindowPlacement Applied { get; private set; }

    /// <summary>Gets the number of native placement attempts.</summary>
    internal int PlacementCount { get; private set; }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint Foreground() => 1;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsWindow(nint window) => ValidAnchor;

    /// <inheritdoc />
    public long Monitor(nint window)
    {
        SelectedWindow = window;
        return window == OtherMonitorWindow ? ExternalProcess : MonitorHandle;
    }

    /// <inheritdoc />
    public bool ReadMonitor(long monitor, out NativeMethods.MonitorInfo information)
    {
        CapturedAnchor = SelectedWindow;
        information = Information;
        return MonitorAvailable;
    }

    /// <inheritdoc />
    public bool ReadPlacement(nint window, out NativeMethods.WindowPlacement placement)
    {
        placement = Placement;
        return PlacementAvailable;
    }

    /// <inheritdoc />
    public bool SetPlacement(nint window, NativeMethods.WindowPlacement placement)
    {
        PlacementCount++;
        Applied = placement;
        return Accepted;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public uint GetProcessId(nint window) => ProcessId;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsMinimized(nint window) => Minimized;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool UsesScreenCoordinates(nint window) => ScreenCoordinates;
}
