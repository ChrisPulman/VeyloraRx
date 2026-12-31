// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines the native call boundary for deterministic testing.</summary>
internal unsafe interface IWindowApi
{
    /// <summary>Reads a process creation timestamp.</summary>
    /// <param name="process">The process handle.</param>
    /// <param name="creation">The creation timestamp.</param>
    /// <param name="exit">The exit timestamp.</param>
    /// <param name="kernel">The kernel duration.</param>
    /// <param name="user">The user duration.</param>
    /// <returns>Nonzero on success.</returns>
    int GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

    /// <summary>Provides native window operations.</summary>
    /// <param name="callback">The callback value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <returns>The operation result.</returns>
    int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint parameter);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    int IsWindowVisible(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="command">The command value.</param>
    /// <returns>The operation result.</returns>
    nint GetWindow(nint window, uint command);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="index">The index value.</param>
    /// <returns>The operation result.</returns>
    nint GetWindowLongPtrW(nint window, int index);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    int GetWindowTextLengthW(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="text">The text value.</param>
    /// <param name="length">The length value.</param>
    /// <returns>The operation result.</returns>
    int GetWindowTextW(nint window, char* text, int length);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="processId">The processId value.</param>
    /// <returns>The operation result.</returns>
    uint GetWindowThreadProcessId(nint window, out uint processId);

    /// <summary>Provides native window operations.</summary>
    /// <returns>The operation result.</returns>
    nint GetForegroundWindow();

    /// <summary>Gets the system desktop shell window.</summary>
    /// <returns>The shell window handle.</returns>
    nint GetShellWindow();

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    int IsIconic(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="command">The command value.</param>
    /// <returns>The operation result.</returns>
    int ShowWindowAsync(nint window, int command);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    int SetForegroundWindow(nint window);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="message">The message value.</param>
    /// <param name="wordParameter">The wordParameter value.</param>
    /// <param name="longParameter">The longParameter value.</param>
    /// <returns>The operation result.</returns>
    int PostMessageW(nint window, uint message, nuint wordParameter, nint longParameter);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="flags">The flags value.</param>
    /// <returns>The operation result.</returns>
    nint MonitorFromWindow(nint window, uint flags);

    /// <summary>Provides native window operations.</summary>
    /// <param name="monitor">The monitor value.</param>
    /// <param name="info">The info value.</param>
    /// <returns>The operation result.</returns>
    int GetMonitorInfoW(nint monitor, ref NativeMethods.MonitorInfo info);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="after">The after value.</param>
    /// <param name="x">The x value.</param>
    /// <param name="y">The y value.</param>
    /// <param name="width">The width value.</param>
    /// <param name="height">The height value.</param>
    /// <param name="flags">The flags value.</param>
    /// <returns>The operation result.</returns>
    int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="attribute">The attribute value.</param>
    /// <param name="value">The returned attribute.</param>
    /// <param name="size">The size value.</param>
    /// <returns>The operation result.</returns>
    int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    /// <summary>Provides native window operations.</summary>
    /// <param name="access">The access value.</param>
    /// <param name="inherit">The inherit value.</param>
    /// <param name="processId">The processId value.</param>
    /// <returns>The operation result.</returns>
    nint OpenProcess(uint access, int inherit, uint processId);

    /// <summary>Provides native window operations.</summary>
    /// <param name="process">The process value.</param>
    /// <param name="flags">The flags value.</param>
    /// <param name="path">The path value.</param>
    /// <param name="length">The length value.</param>
    /// <returns>The operation result.</returns>
    int QueryFullProcessImageNameW(nint process, uint flags, char* path, ref uint length);

    /// <summary>Provides native window operations.</summary>
    /// <param name="process">The process value.</param>
    /// <param name="length">The length value.</param>
    /// <param name="identity">The identity value.</param>
    /// <returns>The operation result.</returns>
    int GetApplicationUserModelId(nint process, ref uint length, char* identity);

    /// <summary>Provides native window operations.</summary>
    /// <param name="handle">The handle value.</param>
    /// <returns>The operation result.</returns>
    int CloseHandle(nint handle);
}
