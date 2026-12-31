// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>Windows entry points.</summary>
internal static partial class NativeMethods
{
    /// <summary>Enumerates desktop monitors.</summary>
    /// <param name="deviceContext">Optional device context.</param>
    /// <param name="rectangle">Optional clipping rectangle.</param>
    /// <param name="callback">Synchronous native callback.</param>
    /// <param name="state">Callback state.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", SetLastError = true)]
    internal static unsafe partial int EnumDisplayMonitors(nint deviceContext, nint rectangle, delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int> callback, nint state);

    /// <summary>Reads monitor metadata.</summary>
    /// <param name="monitor">Monitor handle.</param>
    /// <param name="info">MONITORINFOEXW pointer.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    internal static partial int GetMonitorInfo(nint monitor, nint info);

    /// <summary>Reads effective monitor DPI.</summary>
    /// <param name="monitor">Monitor handle.</param>
    /// <param name="kind">DPI kind.</param>
    /// <param name="horizontal">Horizontal DPI pointer.</param>
    /// <param name="vertical">Vertical DPI pointer.</param>
    /// <returns>HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shcore.dll")]
    internal static partial int GetDpiForMonitor(nint monitor, int kind, nint horizontal, nint vertical);

    /// <summary>Reads system DPI.</summary>
    /// <returns>System DPI.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial uint GetDpiForSystem();

    /// <summary>Finds a window monitor.</summary>
    /// <param name="window">Window handle.</param>
    /// <param name="flags">Fallback mode.</param>
    /// <returns>Monitor handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint window, uint flags);

    /// <summary>Finds a point monitor.</summary>
    /// <param name="point">Packed signed POINT.</param>
    /// <param name="flags">Fallback mode.</param>
    /// <returns>Monitor handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromPoint(long point, uint flags);

    /// <summary>Reads cursor position.</summary>
    /// <param name="point">POINT pointer.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial int GetCursorPos(nint point);

    /// <summary>Calls the Windows API.</summary>
    /// <param name="message">Native message.</param>
    /// <param name="data">Native data.</param>
    /// <returns>Native result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll", EntryPoint = "SHAppBarMessage")]
    internal static partial nuint SendMessage(uint message, nint data);

    /// <summary>Calls the Windows API.</summary>
    /// <param name="window">Native window.</param>
    /// <param name="insertAfter">Native insertAfter.</param>
    /// <param name="left">Native left.</param>
    /// <param name="top">Native top.</param>
    /// <param name="width">Native width.</param>
    /// <param name="height">Native height.</param>
    /// <param name="flags">Native flags.</param>
    /// <returns>Native result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial int SetWindowPos(nint window, nint insertAfter, int left, int top, int width, int height, uint flags);

    /// <summary>Calls the Windows API.</summary>
    /// <param name="index">Native index.</param>
    /// <returns>Native result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetSystemMetrics(int index);
}
