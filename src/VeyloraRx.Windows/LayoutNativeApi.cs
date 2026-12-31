// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Windows;

/// <summary>Forwards documented monitor and placement calls.</summary>
[System.Diagnostics.DebuggerDisplay("Windows layout calls")]
internal sealed unsafe class LayoutNativeApi : ILayoutNativeApi
{
    /// <summary>Defines nearest-monitor fallback.</summary>
    private const uint NearestMonitor = 2;

    /// <summary>Defines extended style access.</summary>
    private const int ExtendedStyle = -20;

    /// <summary>Defines the tool-window coordinate exception.</summary>
    private const nint ToolWindow = 0x80;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint Foreground() => NativeMethods.GetForegroundWindow();

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsWindow(nint window) => NativeMethods.IsWindow(window) != 0;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long Monitor(nint window) => NativeMethods.MonitorFromWindow(window, NearestMonitor);

    /// <inheritdoc />
    public bool ReadMonitor(long monitor, out NativeMethods.MonitorInfo information)
    {
        information = new() { Size = (uint)sizeof(NativeMethods.MonitorInfo) };
        return NativeMethods.GetMonitorInfoW((nint)monitor, ref information) != 0;
    }

    /// <inheritdoc />
    public bool ReadPlacement(nint window, out NativeMethods.WindowPlacement placement)
    {
        placement = new() { Length = (uint)sizeof(NativeMethods.WindowPlacement) };
        return NativeMethods.GetWindowPlacement(window, ref placement) != 0;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool SetPlacement(nint window, NativeMethods.WindowPlacement placement) => NativeMethods.SetWindowPlacement(window, in placement) != 0;

    /// <inheritdoc />
    public uint GetProcessId(nint window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out var process);
        return process;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsMinimized(nint window) => NativeMethods.IsIconic(window) != 0;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool UsesScreenCoordinates(nint window) => (NativeMethods.GetWindowLongPtrW(window, ExtendedStyle) & ToolWindow) != 0;
}
