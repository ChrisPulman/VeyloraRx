// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Declares source-generated Windows imports.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Reads process lifetime timestamps.</summary>
    /// <param name="process">The process handle.</param>
    /// <param name="creation">The creation timestamp.</param>
    /// <param name="exit">The exit timestamp.</param>
    /// <param name="kernel">The kernel duration.</param>
    /// <param name="user">The user duration.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial int GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

    /// <summary>Acquires an apartment COM reference.</summary>
    /// <param name="reserved">The reserved null pointer.</param>
    /// <param name="mode">The apartment model.</param>
    /// <returns>The initialization HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial int CoInitializeEx(nint reserved, uint mode);

    /// <summary>Creates a documented COM interface.</summary>
    /// <param name="classId">The class identity.</param>
    /// <param name="outer">The null aggregation owner.</param>
    /// <param name="context">The activation context.</param>
    /// <param name="interfaceId">The interface identity.</param>
    /// <param name="instance">The returned interface pointer.</param>
    /// <returns>The activation HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    /// <summary>Releases an apartment COM reference.</summary>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial void CoUninitialize();

    /// <summary>Reads asynchronous key state.</summary>
    /// <param name="key">The virtual key code.</param>
    /// <returns>The current asynchronous state.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial short GetAsyncKeyState(int key);

    /// <summary>Inserts a bounded batch of keyboard events.</summary>
    /// <param name="count">The event count.</param>
    /// <param name="inputs">The native INPUT array.</param>
    /// <param name="size">The INPUT structure size.</param>
    /// <returns>The number of accepted events.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial uint SendInput(uint count, byte* inputs, int size);

    /// <summary>Checks a preferred layout anchor.</summary>
    /// <param name="window">The candidate handle.</param>
    /// <returns>Nonzero for a live window.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int IsWindow(nint window);

    /// <summary>Reads complete native window placement.</summary>
    /// <param name="window">The target handle.</param>
    /// <param name="placement">The initialized placement buffer.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetWindowPlacement(nint window, ref WindowPlacement placement);

    /// <summary>Applies complete native window placement.</summary>
    /// <param name="window">The target handle.</param>
    /// <param name="placement">The requested placement.</param>
    /// <returns>Nonzero when accepted.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int SetWindowPlacement(nint window, in WindowPlacement placement);

    /// <summary>Provides native window operations.</summary>
    /// <param name="callback">The callback value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint parameter);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int IsWindowVisible(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="command">The command value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetWindow(nint window, uint command);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="index">The index value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetWindowLongPtrW(nint window, int index);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetWindowTextLengthW(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="text">The text value.</param>
    /// <param name="length">The length value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetWindowTextW(nint window, char* text, int length);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="processId">The processId value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    /// <summary>Provides native window operations.</summary>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    /// <summary>Gets the system desktop shell window.</summary>
    /// <returns>The shell window handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetShellWindow();

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int IsIconic(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="command">The command value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int ShowWindowAsync(nint window, int command);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int SetForegroundWindow(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="message">The message value.</param>
    /// <param name="wordParameter">The wordParameter value.</param>
    /// <param name="longParameter">The longParameter value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int PostMessageW(nint window, uint message, nuint wordParameter, nint longParameter);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="flags">The flags value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint window, uint flags);

    /// <summary>Provides native window operations.</summary>
    /// <param name="monitor">The monitor value.</param>
    /// <param name="info">The info value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="after">The after value.</param>
    /// <param name="x">The x value.</param>
    /// <param name="y">The y value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="height">The height value.</param>
    /// <param name="flags">The flags value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="attribute">The attribute value.</param>
    /// <param name="value">The returned attribute.</param>
    /// <param name="size">The size value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    /// <summary>Provides native window operations.</summary>
    /// <param name="access">The access value.</param>
    /// <param name="inherit">The inherit value.</param>
    /// <param name="processId">The processId value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial nint OpenProcess(uint access, int inherit, uint processId);

    /// <summary>Provides native window operations.</summary>
    /// <param name="process">The process value.</param>
    /// <param name="flags">The flags value.</param>
    /// <param name="path">The path value.</param>
    /// <param name="length">The length value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial int QueryFullProcessImageNameW(nint process, uint flags, char* path, ref uint length);

    /// <summary>Provides native window operations.</summary>
    /// <param name="process">The process value.</param>
    /// <param name="length">The length value.</param>
    /// <param name="identity">The identity value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial int GetApplicationUserModelId(nint process, ref uint length, char* identity);

    /// <summary>Provides native window operations.</summary>
    /// <param name="handle">The handle value.</param>
    /// <returns>The operation result.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial int CloseHandle(nint handle);

    /// <summary>Defines a native screen point.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct Point
    {
        /// <summary>Gets or sets the horizontal coordinate.</summary>
        public int X { get; set; }

        /// <summary>Gets or sets the vertical coordinate.</summary>
        public int Y { get; set; }
    }

    /// <summary>Defines the complete documented WINDOWPLACEMENT ABI.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct WindowPlacement
    {
        /// <summary>Gets or sets the native structure size.</summary>
        public uint Length { get; set; }

        /// <summary>Gets or sets restoration flags.</summary>
        public uint Flags { get; set; }

        /// <summary>Gets or sets the original display state.</summary>
        public uint ShowCommand { get; set; }

        /// <summary>Gets or sets the minimized position.</summary>
        public Point MinimumPosition { get; set; }

        /// <summary>Gets or sets the maximized position.</summary>
        public Point MaximumPosition { get; set; }

        /// <summary>Gets or sets the original normal rectangle.</summary>
        public Rect NormalPosition { get; set; }
    }

    /// <summary>Provides native window operations.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct Rect
    {
        /// <summary>Gets or sets the native window value.</summary>
        public int Left { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public int Top { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public int Right { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public int Bottom { get; set; }
    }

    /// <summary>Provides native window operations.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct MonitorInfo
    {
        /// <summary>Gets or sets the native window value.</summary>
        public uint Size { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public Rect Monitor { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public Rect Work { get; set; }

        /// <summary>Gets or sets the native window value.</summary>
        public uint Flags { get; set; }
    }
}
