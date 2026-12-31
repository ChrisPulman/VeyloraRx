// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Simulates system calls without touching desktop windows.</summary>
[System.Diagnostics.DebuggerDisplay("Fake Windows calls")]
internal sealed unsafe class FakeNativeApi : IWindowApi
{
    /// <summary>Defines the fake work area.</summary>
    private const int WorkLeft = -101;

    /// <summary>Defines the fake work area.</summary>
    private const int WorkTop = -50;

    /// <summary>Defines the fake work area.</summary>
    private const int WorkRight = 100;

    /// <summary>Defines the fake work area.</summary>
    private const int WorkBottom = 200;

    /// <summary>Gets or sets the process creation timestamp.</summary>
    internal long Creation { get; set; } = 42;

    /// <summary>Gets or sets process timestamp availability.</summary>
    internal int TimesResult { get; set; } = 1;

    /// <summary>Gets or sets the owning thread.</summary>
    internal uint ThreadId { get; set; } = 1;

    /// <summary>Gets or sets the process-open count.</summary>
    internal int OpenCount { get; set; }

    /// <summary>Gets or sets the simulated Visible.</summary>
    internal int Visible { get; set; } = 1;

    /// <summary>Gets or sets the simulated Shell.</summary>
    internal long Shell { get; set; }

    /// <summary>Gets or sets the simulated Style.</summary>
    internal long Style { get; set; }

    /// <summary>Gets or sets the simulated Owner.</summary>
    internal long Owner { get; set; }

    /// <summary>Gets or sets the simulated Cloaked.</summary>
    internal int Cloaked { get; set; }

    /// <summary>Gets or sets the simulated DwmResult.</summary>
    internal int DwmResult { get; set; }

    /// <summary>Gets or sets the simulated CaptionLength.</summary>
    internal int CaptionLength { get; set; } = 6;

    /// <summary>Gets or sets the simulated Caption.</summary>
    internal string Caption { get; set; } = "Editor";

    /// <summary>Gets or sets the simulated ProcessId.</summary>
    internal uint ProcessId { get; set; } = 2;

    /// <summary>Gets or sets the simulated Process.</summary>
    internal long Process { get; set; } = 1;

    /// <summary>Gets or sets the simulated ImageResult.</summary>
    internal int ImageResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated Image.</summary>
    internal string Image { get; set; } = "editor.exe";

    /// <summary>Gets or sets the simulated IdentityResult.</summary>
    internal int IdentityResult { get; set; }

    /// <summary>Gets or sets the simulated Identity.</summary>
    internal string Identity { get; set; } = "app.id";

    /// <summary>Gets or sets the simulated Iconic.</summary>
    internal int Iconic { get; set; }

    /// <summary>Gets or sets the simulated Foreground.</summary>
    internal long Foreground { get; set; } = 1;

    /// <summary>Gets or sets the simulated MonitorResult.</summary>
    internal int MonitorResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated ShowResult.</summary>
    internal int ShowResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated PositionResult.</summary>
    internal int PositionResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated CloseResult.</summary>
    internal int CloseResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated ActivationResult.</summary>
    internal int ActivationResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated EnumerationResult.</summary>
    internal int EnumerationResult { get; set; } = 1;

    /// <summary>Gets or sets the simulated ThrowOnCaption.</summary>
    internal bool ThrowOnCaption { get; set; }

    /// <summary>Gets or sets the simulated LastX.</summary>
    internal int LastX { get; set; }

    /// <summary>Gets or sets the simulated LastWidth.</summary>
    internal int LastWidth { get; set; }

    /// <summary>Gets or sets the simulated LastHeight.</summary>
    internal int LastHeight { get; set; }

    /// <summary>Gets or sets the simulated LastShow.</summary>
    internal int LastShow { get; set; }

    /// <summary>Gets or sets the simulated CloseCount.</summary>
    internal int CloseCount { get; set; }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint parameter) => EnumerationResult == 0 ? 0 : callback(1, parameter);

    /// <inheritdoc />
    public int GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user)
    {
        creation = Creation;
        exit = 0;
        kernel = 0;
        user = 0;
        return TimesResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IsWindowVisible(nint window) => Visible;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetWindow(nint window, uint command) => (nint)Owner;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetWindowLongPtrW(nint window, int index) => (nint)Style;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetWindowTextLengthW(nint window)
    {
        if (ThrowOnCaption)
        {
            throw new InvalidOperationException("Test failure");
        }

        return CaptionLength;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetWindowTextW(nint window, char* text, int length)
    {
        Caption.AsSpan().CopyTo(new(text, length));
        return Caption.Length;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public uint GetWindowThreadProcessId(nint window, out uint processId)
    {
        processId = ProcessId;
        return ThreadId;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetForegroundWindow() => (nint)Foreground;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint GetShellWindow() => (nint)Shell;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IsIconic(nint window) => Iconic;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int ShowWindowAsync(nint window, int command)
    {
        LastShow = command;
        return ShowResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int SetForegroundWindow(nint window) => ActivationResult;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int PostMessageW(nint window, uint message, nuint wordParameter, nint longParameter)
    {
        CloseCount++;
        return CloseResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint MonitorFromWindow(nint window, uint flags) => 1;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetMonitorInfoW(nint monitor, ref NativeMethods.MonitorInfo info)
    {
        info.Work = new NativeMethods.Rect { Left = WorkLeft, Top = WorkTop, Right = WorkRight, Bottom = WorkBottom };
        return MonitorResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags)
    {
        LastX = x;
        LastWidth = width;
        LastHeight = height;
        return PositionResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size)
    {
        value = Cloaked;
        return DwmResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint OpenProcess(uint access, int inherit, uint processId)
    {
        OpenCount++;
        return (nint)Process;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int QueryFullProcessImageNameW(nint process, uint flags, char* path, ref uint length)
    {
        Image.AsSpan().CopyTo(new(path, (int)length));
        length = (uint)Image.Length;
        return ImageResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetApplicationUserModelId(nint process, ref uint length, char* identity)
    {
        Identity.AsSpan().CopyTo(new(identity, (int)length));
        length = (uint)Identity.Length + 1;
        return IdentityResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CloseHandle(nint handle) => 1;
}
