// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>Reads the current desktop monitor topology without changing OS state.</summary>
public static class MonitorTopology
{
    /// <summary>Uses the nearest monitor when a point or window lies outside all displays.</summary>
    private const uint NearestMonitor = 2;

    /// <summary>Standard Windows DPI.</summary>
    private const int DefaultDpi = 96;

    /// <summary>Enumerates monitor handles, device names, physical geometry and effective DPI.</summary>
    /// <returns>A new topology snapshot; re-enumerate after display changes.</returns>
    public static DisplayMonitor[] Enumerate()
    {
        var monitors = new List<DisplayMonitor>();
        EnumerateHandles(handle => monitors.Add(ReadMonitor(handle)));
        return [.. monitors];
    }

    /// <summary>Finds the nearest monitor to a native window.</summary>
    /// <param name="window">Host window handle; zero selects the primary display.</param>
    /// <returns>A monitor handle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint ForWindow(nint window) => NativeMethods.MonitorFromWindow(window, NearestMonitor);

    /// <summary>Finds the monitor nearest the current cursor position.</summary>
    /// <returns>A monitor handle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint ForPointer() => ForPointer(NativeMethods.GetCursorPos);

    /// <summary>Finds a cursor monitor using the specified reader.</summary>
    /// <param name="read">Cursor reader.</param>
    /// <returns>A monitor handle.</returns>
    internal static unsafe nint ForPointer(Func<nint, int> read)
    {
        long point = 0;
        return read((nint)(&point)) == 0 ? ForWindow(0) : NativeMethods.MonitorFromPoint(point, NearestMonitor);
    }

    /// <summary>Enumerates handles and safely propagates managed callback failures.</summary>
    /// <param name="visitor">Synchronous monitor visitor.</param>
    /// <exception cref="Win32Exception">Windows enumeration failed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EnumerateHandles(Action<nint> visitor) => EnumerateHandles(visitor, EnumerateNative);

    /// <summary>Runs a native enumeration with managed callback lifetime protection.</summary>
    /// <param name="visitor">Monitor visitor.</param>
    /// <param name="enumerate">Native enumeration transport.</param>
    /// <exception cref="Win32Exception">Windows enumeration failed.</exception>
    internal static unsafe void EnumerateHandles(Action<nint> visitor, Func<nint, nint, int> enumerate)
    {
        var state = new EnumerationState(visitor);
        var token = GCHandle.Alloc(state);
        try
        {
            var callback = (nint)(delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int>)&CollectMonitor;
            var result = enumerate(callback, GCHandle.ToIntPtr(token));
            state.Error?.Throw();
            if (result == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
        finally
        {
            token.Free();
        }
    }

    /// <summary>Reads native monitor metadata.</summary>
    /// <param name="handle">Monitor handle.</param>
    /// <returns>A monitor snapshot.</returns>
    /// <exception cref="Win32Exception">The monitor is no longer available.</exception>
    internal static unsafe DisplayMonitor ReadMonitor(nint handle)
    {
        const int InfoSize = 104;
        const int DeviceOffset = 40;
        const int WorkAreaOffset = 20;
        const int FlagsOffset = 36;
        var info = stackalloc byte[InfoSize];
        *(int*)info = InfoSize;
        if (NativeMethods.GetMonitorInfo(handle, (nint)info) == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new(
            handle,
            new((char*)(info + DeviceOffset)),
            ReadRectangle(info + sizeof(int)),
            ReadRectangle(info + WorkAreaOffset),
            ResolveDpi(() => ReadDpi(handle), ReadSystemDpi),
            (*(uint*)(info + FlagsOffset) & 1) != 0);
    }

    /// <summary>Resolves optional per-monitor and system DPI APIs, falling back to standard DPI.</summary>
    /// <param name="monitorDpi">Per-monitor DPI reader.</param>
    /// <param name="systemDpi">System DPI reader.</param>
    /// <returns>A positive effective DPI.</returns>
    internal static int ResolveDpi(Func<int> monitorDpi, Func<int> systemDpi)
    {
        var value = TryDpi(monitorDpi);
        if (value > 0)
        {
            return value;
        }

        value = TryDpi(systemDpi);
        return value > 0 ? value : DefaultDpi;
    }

    /// <summary>Reads effective DPI through Shcore.</summary>
    /// <param name="monitor">Monitor handle.</param>
    /// <returns>DPI, or zero when unavailable.</returns>
    internal static unsafe int ReadDpi(nint monitor)
    {
        uint horizontal = 0;
        uint vertical = 0;
        var result = NativeMethods.GetDpiForMonitor(monitor, 0, (nint)(&horizontal), (nint)(&vertical));
        return result >= 0 ? (int)horizontal : 0;
    }

    /// <summary>Reads system DPI for the fallback chain.</summary>
    /// <returns>System DPI.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadSystemDpi() => (int)NativeMethods.GetDpiForSystem();

    /// <summary>Reads a native RECT with signed coordinates.</summary>
    /// <param name="pointer">RECT pointer.</param>
    /// <returns>Physical rectangle.</returns>
    internal static unsafe DisplayBounds ReadRectangle(byte* pointer)
    {
        var values = (int*)pointer;
        return new(values[0], values[1], values[2], values[3]);
    }

    /// <summary>Runs the synchronous Windows monitor enumeration.</summary>
    /// <param name="callback">Native callback.</param>
    /// <param name="state">Managed state token.</param>
    /// <returns>Native success flag.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int EnumerateNative(nint callback, nint state) =>
        NativeMethods.EnumDisplayMonitors(0, 0, (delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int>)callback, state);

    /// <summary>Calls optional DPI API entry points.</summary>
    /// <param name="read">Native reader.</param>
    /// <returns>DPI, or zero if the API is unavailable.</returns>
    private static int TryDpi(Func<int> read)
    {
        try
        {
            return read();
        }
        catch (DllNotFoundException)
        {
            return 0;
        }
        catch (EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>Collects native callbacks without unwinding managed exceptions through Windows.</summary>
    /// <param name="monitor">Monitor handle.</param>
    /// <param name="deviceContext">Unused native device context.</param>
    /// <param name="rectangle">Unused native rectangle.</param>
    /// <param name="token">Managed state token.</param>
    /// <returns>Whether enumeration should continue.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int CollectMonitor(nint monitor, nint deviceContext, nint rectangle, nint token)
    {
        var state = (EnumerationState)GCHandle.FromIntPtr(token).Target!;
        try
        {
            state.Visitor(monitor);
            return 1;
        }
        catch (Exception error)
        {
            state.Error = ExceptionDispatchInfo.Capture(error);
            return 0;
        }
    }

    /// <summary>Owns callback state for one synchronous enumeration.</summary>
    /// <param name="visitor">Monitor visitor.</param>
    [System.Diagnostics.DebuggerDisplay("Monitor enumeration")]
    private sealed class EnumerationState(Action<nint> visitor)
    {
        /// <summary>Gets the monitor callback.</summary>
        internal Action<nint> Visitor { get; } = visitor;

        /// <summary>Gets or sets a managed callback failure.</summary>
        internal ExceptionDispatchInfo? Error { get; set; }
    }
}
