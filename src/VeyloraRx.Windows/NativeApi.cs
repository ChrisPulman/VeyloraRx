// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Forwards calls to the Windows system libraries.</summary>
[System.Diagnostics.DebuggerDisplay("Windows system calls")]
internal sealed unsafe class NativeApi : IWindowApi
{
    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user) => NativeMethods.GetProcessTimes(process, out creation, out exit, out kernel, out user);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint parameter) => NativeMethods.EnumWindows(callback, parameter);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IsWindowVisible(nint window) => NativeMethods.IsWindowVisible(window);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetWindow(nint window, uint command) => NativeMethods.GetWindow(window, command);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetWindowLongPtrW(nint window, int index) => NativeMethods.GetWindowLongPtrW(window, index);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetWindowTextLengthW(nint window) => NativeMethods.GetWindowTextLengthW(window);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetWindowTextW(nint window, char* text, int length) => NativeMethods.GetWindowTextW(window, text, length);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public uint GetWindowThreadProcessId(nint window, out uint processId) => NativeMethods.GetWindowThreadProcessId(window, out processId);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetForegroundWindow() => NativeMethods.GetForegroundWindow();

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetShellWindow() => NativeMethods.GetShellWindow();

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IsIconic(nint window) => NativeMethods.IsIconic(window);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int ShowWindowAsync(nint window, int command) => NativeMethods.ShowWindowAsync(window, command);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int SetForegroundWindow(nint window) => NativeMethods.SetForegroundWindow(window);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int PostMessageW(nint window, uint message, nuint wordParameter, nint longParameter) => NativeMethods.PostMessageW(window, message, wordParameter, longParameter);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint MonitorFromWindow(nint window, uint flags) => NativeMethods.MonitorFromWindow(window, flags);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetMonitorInfoW(nint monitor, ref NativeMethods.MonitorInfo info) => NativeMethods.GetMonitorInfoW(monitor, ref info);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags) => NativeMethods.SetWindowPos(window, after, x, y, width, height, flags);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size) => NativeMethods.DwmGetWindowAttribute(window, attribute, out value, size);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint OpenProcess(uint access, int inherit, uint processId) => NativeMethods.OpenProcess(access, inherit, processId);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int QueryFullProcessImageNameW(nint process, uint flags, char* path, ref uint length) => NativeMethods.QueryFullProcessImageNameW(process, flags, path, ref length);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetApplicationUserModelId(nint process, ref uint length, char* identity) => NativeMethods.GetApplicationUserModelId(process, ref length, identity);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CloseHandle(nint handle) => NativeMethods.CloseHandle(handle);
}
